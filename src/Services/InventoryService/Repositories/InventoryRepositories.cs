using InventoryService.Data;
using InventoryService.Models;
using Microsoft.EntityFrameworkCore;

namespace InventoryService.Repositories;

public interface IDrugRepository
{
    Task<IEnumerable<Drug>> GetAllAsync(bool availableOnly = false);
    Task<Drug?> GetByIdAsync(int drugId);
    Task<IEnumerable<Drug>> GetLowStockAsync();
    Task<IEnumerable<Drug>> GetExpiredAsync();
    Task<IEnumerable<Drug>> SearchAsync(string? drugName);
    Task<Drug> AddAsync(Drug drug);
    Task UpdateAsync(Drug drug);
    Task UpdateRangeAtomicAsync(IEnumerable<Drug> drugs);
    Task<bool> DeleteAsync(int drugId);
    Task<bool> ExistsAsync(int drugId);
}

public class DrugRepository : IDrugRepository
{
    private readonly InventoryDbContext _context;

    public DrugRepository(InventoryDbContext context)
    {
        _context = context;
    }

    public async Task<IEnumerable<Drug>> GetAllAsync(bool availableOnly = false)
    {
        IQueryable<Drug> query = _context.Drugs.AsNoTracking();
        if (availableOnly)
        {
            query = query.Where(d => d.IsAvailable && d.Quantity > 0 && d.ExpiryDate > DateTime.UtcNow);
        }
        return await query.OrderBy(d => d.DrugName).ToListAsync();
    }

    public async Task<Drug?> GetByIdAsync(int drugId)
    {
        return await _context.Drugs.FirstOrDefaultAsync(d => d.DrugId == drugId);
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
            .Where(d => d.ExpiryDate < DateTime.UtcNow)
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

    public async Task UpdateRangeAtomicAsync(IEnumerable<Drug> drugs)
    {
        var drugList = drugs.ToList();
        if (!drugList.Any())
        {
            return;
        }

        if (_context.Database.IsRelational())
        {
            var strategy = _context.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    _context.Drugs.UpdateRange(drugList);
                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                }
                catch
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            });
        }
        else
        {
            _context.Drugs.UpdateRange(drugList);
            await _context.SaveChangesAsync();
        }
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
    Task<Inventory> AddInwardStockAtomicAsync(Inventory inventory, Drug drug);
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
            .FirstOrDefaultAsync(i => i.InventoryId == inventoryId);
    }

    public async Task<Inventory> AddAsync(Inventory inventory)
    {
        await _context.Inventories.AddAsync(inventory);
        await _context.SaveChangesAsync();
        return inventory;
    }

    public async Task<Inventory> AddInwardStockAtomicAsync(Inventory inventory, Drug drug)
    {
        if (_context.Database.IsRelational())
        {
            var strategy = _context.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    await _context.Inventories.AddAsync(inventory);
                    _context.Drugs.Update(drug);
                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                }
                catch
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            });
        }
        else
        {
            await _context.Inventories.AddAsync(inventory);
            _context.Drugs.Update(drug);
            await _context.SaveChangesAsync();
        }

        return inventory;
    }
}
