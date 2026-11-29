using InventoryService.Data;
using InventoryService.Models;
using Microsoft.EntityFrameworkCore;

namespace InventoryService.Repositories;

public interface IDrugRepository
{
    Task<IEnumerable<Drug>> GetAllAsync();
    Task<Drug?> GetByIdAsync(int drugId);
    Task<IEnumerable<Drug>> GetByIdsAsync(IEnumerable<int> drugIds);
    Task<IEnumerable<Drug>> GetLowStockAsync();
    Task<IEnumerable<Drug>> GetExpiredAsync();
    Task<IEnumerable<Drug>> SearchAsync(string? drugName);
    Task<Drug> AddAsync(Drug drug);
    Task UpdateAsync(Drug drug);
    Task SaveChangesAsync();
    Task ExecuteInTransactionAsync(Func<Task> action);
    Task<bool> DeleteAsync(int drugId);
    Task<bool> ExistsAsync(int drugId);
    Task<decimal?> GetLatestPurchasePriceAsync(int drugId);
    Task<Dictionary<int, decimal>> GetLatestPurchasePricesAsync();
    Task<bool> TryDeductDrugStockAtomicAsync(int drugId, int quantity);
    Task<bool> TryIncrementDrugStockAtomicAsync(int drugId, int quantityToAdd);
    Task<List<StockBatch>> GetAvailableBatchesFifoAsync(int drugId);
    Task<bool> TryDeductBatchAtomicAsync(int stockBatchId, int quantity);
    Task TryRestoreBatchAtomicAsync(int stockBatchId, int quantity);
    Task AddStockBatchAsync(StockBatch batch);
    Task<List<OrderBatchAllocation>> GetAllocationsByOrderIdAsync(int orderId);
    Task AddOrderBatchAllocationsAsync(IEnumerable<OrderBatchAllocation> allocations);
}

public class DrugRepository : IDrugRepository
{
    private readonly InventoryDbContext _context;

    public DrugRepository(InventoryDbContext context)
    {
        _context = context;
    }

    public async Task<IEnumerable<Drug>> GetAllAsync()
    {
        var today = DateTime.Today;
        return await _context.Drugs
            .AsNoTracking()
            .Where(d => d.ExpiryDate >= today && d.Quantity > d.MinimumStockQuantity)
            .OrderBy(d => d.DrugName)
            .ToListAsync();
    }

    public async Task<Drug?> GetByIdAsync(int drugId)
    {
        return await _context.Drugs.FirstOrDefaultAsync(d => d.DrugId == drugId);
    }

    public async Task<IEnumerable<Drug>> GetByIdsAsync(IEnumerable<int> drugIds)
    {
        var ids = drugIds.Distinct().ToList();
        return await _context.Drugs.Where(d => ids.Contains(d.DrugId)).ToListAsync();
    }

    public async Task<IEnumerable<Drug>> GetLowStockAsync()
    {
        return await _context.Drugs
            .AsNoTracking()
            .Where(d => d.Quantity <= d.MinimumStockQuantity)
            .OrderBy(d => d.Quantity)
            .ToListAsync();
    }

    public async Task<IEnumerable<Drug>> GetExpiredAsync()
    {
        return await _context.Drugs
            .AsNoTracking()
            .Where(d => d.ExpiryDate <= DateTime.UtcNow)
            .OrderBy(d => d.ExpiryDate)
            .ToListAsync();
    }

    public async Task<IEnumerable<Drug>> SearchAsync(string? drugName)
    {
        IQueryable<Drug> q = _context.Drugs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(drugName))
        {
            var trimmed = drugName.Trim();
            q = q.Where(d => d.DrugName.Contains(trimmed));
        }

        return await q.OrderBy(d => d.DrugName).ToListAsync();
    }

    public async Task<Drug> AddAsync(Drug drug)
    {
        await _context.Drugs.AddAsync(drug);
        await _context.SaveChangesAsync();
        return drug;
    }

    public async Task UpdateAsync(Drug drug)
    {
        _context.Drugs.Update(drug);
        await _context.SaveChangesAsync();
    }

    public async Task SaveChangesAsync()
    {
        await _context.SaveChangesAsync();
    }

    public async Task ExecuteInTransactionAsync(Func<Task> action)
    {
        if (!_context.Database.IsRelational())
        {
            await action();
            return;
        }

        var strategy = _context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            await action();
            await transaction.CommitAsync();
        });
    }

    public async Task<bool> DeleteAsync(int drugId)
    {
        var drug = await _context.Drugs.FindAsync(drugId);
        if (drug == null) return false;

        _context.Drugs.Remove(drug);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> ExistsAsync(int drugId)
    {
        return await _context.Drugs.AnyAsync(d => d.DrugId == drugId);
    }

    public async Task<decimal?> GetLatestPurchasePriceAsync(int drugId)
    {
        return await _context.Inventories
            .AsNoTracking()
            .Where(i => i.DrugId == drugId)
            .OrderByDescending(i => i.SupplyDate)
            .ThenByDescending(i => i.InventoryId)
            .Select(i => (decimal?)i.PurchasePrice)
            .FirstOrDefaultAsync();
    }

    public async Task<Dictionary<int, decimal>> GetLatestPurchasePricesAsync()
    {
        var allInventories = await _context.Inventories
            .AsNoTracking()
            .OrderByDescending(i => i.SupplyDate)
            .ThenByDescending(i => i.InventoryId)
            .Select(i => new { i.DrugId, i.PurchasePrice })
            .ToListAsync();

        var result = new Dictionary<int, decimal>();
        foreach (var item in allInventories)
        {
            result.TryAdd(item.DrugId, item.PurchasePrice);
        }
        return result;
    }

    public async Task<bool> TryDeductDrugStockAtomicAsync(int drugId, int quantity)
    {
        if (!_context.Database.IsRelational())
        {
            var drug = await _context.Drugs.FirstOrDefaultAsync(d => d.DrugId == drugId);
            if (drug == null || !drug.IsAvailable || drug.ExpiryDate <= DateTime.UtcNow || drug.Quantity < quantity)
            {
                return false;
            }

            drug.Quantity -= quantity;
            drug.IsAvailable = drug.Quantity > 0 && drug.ExpiryDate > DateTime.UtcNow;
            drug.UpdatedDate = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return true;
        }

        var rowsAffected = await _context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE Drugs
            SET Quantity = Quantity - {quantity},
                IsAvailable = CASE
                    WHEN (Quantity - {quantity}) > 0 AND ExpiryDate > GETUTCDATE() THEN CAST(1 AS bit)
                    ELSE CAST(0 AS bit)
                END,
                UpdatedDate = GETUTCDATE()
            WHERE DrugId = {drugId}
              AND IsAvailable = 1
              AND ExpiryDate > GETUTCDATE()
              AND Quantity >= {quantity}
            """);

        return rowsAffected == 1;
    }

    public async Task<bool> TryIncrementDrugStockAtomicAsync(int drugId, int quantityToAdd)
    {
        if (!_context.Database.IsRelational())
        {
            var drug = await _context.Drugs.FirstOrDefaultAsync(d => d.DrugId == drugId);
            if (drug == null || (long)drug.Quantity + quantityToAdd > int.MaxValue)
            {
                return false;
            }

            drug.Quantity += quantityToAdd;
            drug.IsAvailable = drug.Quantity > 0 && drug.ExpiryDate > DateTime.UtcNow;
            drug.UpdatedDate = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return true;
        }

        var rowsAffected = await _context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE Drugs
            SET Quantity = Quantity + {quantityToAdd},
                IsAvailable = CASE
                    WHEN (Quantity + {quantityToAdd}) > 0 AND ExpiryDate > GETUTCDATE() THEN CAST(1 AS bit)
                    ELSE IsAvailable
                END,
                UpdatedDate = GETUTCDATE()
            WHERE DrugId = {drugId}
              AND CAST(Quantity AS bigint) + {quantityToAdd} <= 2147483647
            """);

        return rowsAffected == 1;
    }

    public async Task<List<StockBatch>> GetAvailableBatchesFifoAsync(int drugId)
    {
        if (!_context.Database.IsRelational())
        {
            return await _context.StockBatches
                .Where(b => b.DrugId == drugId && b.RemainingQuantity > 0)
                .OrderBy(b => b.SupplyDate)
                .ThenBy(b => b.InventoryId ?? int.MaxValue)
                .ThenBy(b => b.StockBatchId)
                .ToListAsync();
        }

        return await _context.StockBatches
            .FromSqlInterpolated($"""
                SELECT *
                FROM StockBatches WITH (UPDLOCK, ROWLOCK)
                WHERE DrugId = {drugId} AND RemainingQuantity > 0
                ORDER BY SupplyDate ASC, CASE WHEN InventoryId IS NULL THEN 1 ELSE 0 END ASC, InventoryId ASC, StockBatchId ASC
                """)
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task<bool> TryDeductBatchAtomicAsync(int stockBatchId, int quantity)
    {
        if (!_context.Database.IsRelational())
        {
            var batch = await _context.StockBatches.FirstOrDefaultAsync(b => b.StockBatchId == stockBatchId);
            if (batch == null || batch.RemainingQuantity < quantity)
            {
                return false;
            }

            batch.RemainingQuantity -= quantity;
            await _context.SaveChangesAsync();
            return true;
        }

        var rowsAffected = await _context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE StockBatches
            SET RemainingQuantity = RemainingQuantity - {quantity}
            WHERE StockBatchId = {stockBatchId}
              AND RemainingQuantity >= {quantity}
            """);

        return rowsAffected == 1;
    }

    public async Task TryRestoreBatchAtomicAsync(int stockBatchId, int quantity)
    {
        if (!_context.Database.IsRelational())
        {
            var batch = await _context.StockBatches.FirstOrDefaultAsync(b => b.StockBatchId == stockBatchId);
            if (batch != null)
            {
                batch.RemainingQuantity += quantity;
                await _context.SaveChangesAsync();
            }
            return;
        }

        await _context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE StockBatches
            SET RemainingQuantity = RemainingQuantity + {quantity}
            WHERE StockBatchId = {stockBatchId}
            """);
    }

    public async Task AddStockBatchAsync(StockBatch batch)
    {
        await _context.StockBatches.AddAsync(batch);
        await _context.SaveChangesAsync();
    }

    public async Task<List<OrderBatchAllocation>> GetAllocationsByOrderIdAsync(int orderId)
    {
        return await _context.OrderBatchAllocations
            .Where(a => a.OrderId == orderId)
            .OrderBy(a => a.DrugId)
            .ThenBy(a => a.OrderBatchAllocationId)
            .ToListAsync();
    }

    public async Task AddOrderBatchAllocationsAsync(IEnumerable<OrderBatchAllocation> allocations)
    {
        await _context.OrderBatchAllocations.AddRangeAsync(allocations);
        await _context.SaveChangesAsync();
    }
}

public interface ISupplierRepository
{
    Task<IEnumerable<Supplier>> GetAllAsync();
    Task<Supplier?> GetByIdAsync(int supplierId);
    Task<Supplier> AddAsync(Supplier supplier);
    Task UpdateAsync(Supplier supplier);
    Task<bool> DeleteAsync(int supplierId);
    Task<bool> ExistsAsync(int supplierId);
}

public class SupplierRepository : ISupplierRepository
{
    private readonly InventoryDbContext _context;

    public SupplierRepository(InventoryDbContext context)
    {
        _context = context;
    }

    public async Task<IEnumerable<Supplier>> GetAllAsync()
    {
        return await _context.Suppliers.AsNoTracking().OrderBy(s => s.SupplierName).ToListAsync();
    }

    public async Task<Supplier?> GetByIdAsync(int supplierId)
    {
        return await _context.Suppliers.FirstOrDefaultAsync(s => s.SupplierId == supplierId);
    }

    public async Task<Supplier> AddAsync(Supplier supplier)
    {
        await _context.Suppliers.AddAsync(supplier);
        await _context.SaveChangesAsync();
        return supplier;
    }

    public async Task UpdateAsync(Supplier supplier)
    {
        _context.Suppliers.Update(supplier);
        await _context.SaveChangesAsync();
    }

    public async Task<bool> DeleteAsync(int supplierId)
    {
        var supplier = await _context.Suppliers.FindAsync(supplierId);
        if (supplier == null) return false;

        _context.Suppliers.Remove(supplier);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> ExistsAsync(int supplierId)
    {
        return await _context.Suppliers.AnyAsync(s => s.SupplierId == supplierId);
    }
}

public interface IInventoryRepository
{
    Task<IEnumerable<Inventory>> GetAllWithDetailsAsync();
    Task<Inventory?> GetByIdAsync(int inventoryId);
    Task<Inventory> AddAsync(Inventory inventory);
    Task<Inventory> AddStockAtomicAsync(Inventory inventory, StockBatch batch, int drugId, int quantitySupplied);
}

public class InventoryRepository : IInventoryRepository
{
    private readonly InventoryDbContext _context;

    public InventoryRepository(InventoryDbContext context)
    {
        _context = context;
    }

    public async Task<IEnumerable<Inventory>> GetAllWithDetailsAsync()
    {
        return await _context.Inventories
            .Include(i => i.Supplier)
            .Include(i => i.Drug)
            .AsNoTracking()
            .OrderByDescending(i => i.SupplyDate)
            .ToListAsync();
    }

    public async Task<Inventory?> GetByIdAsync(int inventoryId)
    {
        return await _context.Inventories
            .Include(i => i.Supplier)
            .Include(i => i.Drug)
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.InventoryId == inventoryId);
    }

    public async Task<Inventory> AddAsync(Inventory inventory)
    {
        await _context.Inventories.AddAsync(inventory);
        await _context.SaveChangesAsync();
        return inventory;
    }

    public async Task<Inventory> AddStockAtomicAsync(Inventory inventory, StockBatch batch, int drugId, int quantitySupplied)
    {
        async Task<Inventory> ExecuteCoreAsync()
        {
            await _context.Inventories.AddAsync(inventory);
            await _context.SaveChangesAsync();

            batch.InventoryId = inventory.InventoryId;
            await _context.StockBatches.AddAsync(batch);

            if (!_context.Database.IsRelational())
            {
                var drug = await _context.Drugs.FirstOrDefaultAsync(d => d.DrugId == drugId)
                    ?? throw new InvalidOperationException($"Drug with ID {drugId} was not found.");
                if ((long)drug.Quantity + quantitySupplied > int.MaxValue)
                {
                    throw new InvalidOperationException("Stock quantity overflow.");
                }

                drug.Quantity += quantitySupplied;
                if (drug.Quantity > 0 && drug.ExpiryDate > DateTime.UtcNow)
                {
                    drug.IsAvailable = true;
                }
                drug.UpdatedDate = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                return inventory;
            }

            await _context.SaveChangesAsync();
            var rowsAffected = await _context.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE Drugs
                SET Quantity = Quantity + {quantitySupplied},
                    IsAvailable = CASE
                        WHEN (Quantity + {quantitySupplied}) > 0 AND ExpiryDate > GETUTCDATE() THEN CAST(1 AS bit)
                        ELSE IsAvailable
                    END,
                    UpdatedDate = GETUTCDATE()
                WHERE DrugId = {drugId}
                  AND CAST(Quantity AS bigint) + {quantitySupplied} <= 2147483647
                """);

            if (rowsAffected != 1)
            {
                throw new InvalidOperationException($"Failed to increment stock for DrugId {drugId} (missing drug or quantity overflow).");
            }

            return inventory;
        }

        if (!_context.Database.IsRelational())
        {
            return await ExecuteCoreAsync();
        }

        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            var created = await ExecuteCoreAsync();
            await transaction.CommitAsync();
            return created;
        });
    }
}
