using Common;
using InventoryService.DTOs;
using InventoryService.Models;
using InventoryService.Repositories;
using Microsoft.Extensions.Logging;

namespace InventoryService.Services;

public interface IDrugService
{
    Task<ApiResponse<IEnumerable<DrugDto>>> GetAllDrugsAsync();
    Task<ApiResponse<DrugDto>> GetDrugByIdAsync(int drugId);
    Task<ApiResponse<IEnumerable<DrugDto>>> GetLowStockDrugsAsync();
    Task<ApiResponse<IEnumerable<DrugDto>>> GetExpiredDrugsAsync();
    Task<ApiResponse<IEnumerable<DrugDto>>> SearchDrugsAsync(string? drugName);
    Task<ApiResponse<DrugDto>> CreateDrugAsync(CreateDrugDto dto);
    Task<ApiResponse<DrugDto>> UpdateDrugAsync(int drugId, UpdateDrugDto dto);
    Task<ApiResponse<bool>> DeleteDrugAsync(int drugId);
    Task<ApiResponse<StockCheckResultDto>> CheckAvailabilityAsync(DeductStockRequestDto request);
    Task<ApiResponse<DeductStockResultDto>> DeductStockAsync(DeductStockRequestDto request);
    Task<ApiResponse<bool>> RestoreStockAsync(DeductStockRequestDto request);
}

public class DrugService : IDrugService
{
    private readonly IDrugRepository _drugRepository;
    private readonly ILogger<DrugService> _logger;

    public DrugService(IDrugRepository drugRepository, ILogger<DrugService> logger)
    {
        _drugRepository = drugRepository;
        _logger = logger;
    }

    public async Task<ApiResponse<IEnumerable<DrugDto>>> GetAllDrugsAsync()
    {
        var drugs = await _drugRepository.GetAllAsync();
        var latestPrices = await _drugRepository.GetLatestPurchasePricesAsync();
        var dtos = drugs.Select(d => MapToDto(d, latestPrices.TryGetValue(d.DrugId, out var p) ? p : null));
        return ApiResponse<IEnumerable<DrugDto>>.SuccessResult(dtos, "Drugs retrieved successfully.");
    }

    public async Task<ApiResponse<DrugDto>> GetDrugByIdAsync(int drugId)
    {
        var drug = await _drugRepository.GetByIdAsync(drugId);
        if (drug == null)
        {
            return ApiResponse<DrugDto>.FailureResult($"Drug with ID {drugId} was not found.");
        }
        var latestPrice = await _drugRepository.GetLatestPurchasePriceAsync(drugId);
        return ApiResponse<DrugDto>.SuccessResult(MapToDto(drug, latestPrice));
    }

    public async Task<ApiResponse<IEnumerable<DrugDto>>> GetLowStockDrugsAsync()
    {
        var drugs = await _drugRepository.GetLowStockAsync();
        var dtos = drugs.Select(d => MapToDto(d));
        return ApiResponse<IEnumerable<DrugDto>>.SuccessResult(dtos, "Low stock medicines retrieved successfully.");
    }

    public async Task<ApiResponse<IEnumerable<DrugDto>>> GetExpiredDrugsAsync()
    {
        var drugs = await _drugRepository.GetExpiredAsync();
        var dtos = drugs.Select(d => MapToDto(d));
        return ApiResponse<IEnumerable<DrugDto>>.SuccessResult(dtos, "Expired medicines retrieved successfully.");
    }

    public async Task<ApiResponse<IEnumerable<DrugDto>>> SearchDrugsAsync(string? drugName)
    {
        var drugs = await _drugRepository.SearchAsync(drugName);
        var dtos = drugs.Select(d => MapToDto(d));
        return ApiResponse<IEnumerable<DrugDto>>.SuccessResult(dtos, "Matching drugs retrieved successfully.");
    }

    public async Task<ApiResponse<DrugDto>> CreateDrugAsync(CreateDrugDto dto)
    {
        var validationErrors = DrugValidationHelper.Validate(
            dto.Price,
            dto.Quantity,
            dto.MinimumStockQuantity,
            dto.ManufacturingDate,
            dto.ExpiryDate);
        if (validationErrors.Count > 0)
        {
            return ApiResponse<DrugDto>.FailureResult(validationErrors[0], validationErrors);
        }

        var drugName = dto.DrugName.Trim();

        var drug = new Drug
        {
            DrugName = drugName,
            Description = dto.Description?.Trim(),
            Price = dto.Price,
            ManufacturingDate = dto.ManufacturingDate,
            ExpiryDate = dto.ExpiryDate,
            Quantity = dto.Quantity,
            MinimumStockQuantity = dto.MinimumStockQuantity,
            IsAvailable = dto.IsAvailable && dto.Quantity > 0,
            CreatedDate = DateTime.UtcNow
        };

        var created = await _drugRepository.AddAsync(drug);
        if (created.Quantity > 0)
        {
            await _drugRepository.AddStockBatchAsync(new StockBatch
            {
                DrugId = created.DrugId,
                InventoryId = null,
                PurchasePrice = null,
                InitialQuantity = created.Quantity,
                RemainingQuantity = created.Quantity,
                SupplyDate = created.CreatedDate,
                IsOpeningStock = true
            });
        }

        return ApiResponse<DrugDto>.SuccessResult(MapToDto(created), "Drug added successfully.");
    }

    public async Task<ApiResponse<DrugDto>> UpdateDrugAsync(int drugId, UpdateDrugDto dto)
    {
        var drug = await _drugRepository.GetByIdAsync(drugId);
        if (drug == null)
        {
            return ApiResponse<DrugDto>.FailureResult($"Drug with ID {drugId} was not found.");
        }

        var validationErrors = DrugValidationHelper.Validate(
            dto.Price,
            dto.Quantity,
            dto.MinimumStockQuantity,
            dto.ManufacturingDate,
            dto.ExpiryDate);
        if (validationErrors.Count > 0)
        {
            return ApiResponse<DrugDto>.FailureResult(validationErrors[0], validationErrors);
        }

        var drugName = dto.DrugName.Trim();

        drug.DrugName = drugName;
        drug.Description = dto.Description?.Trim();
        drug.Price = dto.Price;
        drug.ManufacturingDate = dto.ManufacturingDate;
        drug.ExpiryDate = dto.ExpiryDate;
        drug.Quantity = dto.Quantity;
        drug.MinimumStockQuantity = dto.MinimumStockQuantity;
        drug.IsAvailable = dto.IsAvailable && dto.Quantity > 0;
        drug.UpdatedDate = DateTime.UtcNow;

        await _drugRepository.UpdateAsync(drug);
        return ApiResponse<DrugDto>.SuccessResult(MapToDto(drug), "Drug updated successfully.");
    }

    public async Task<ApiResponse<bool>> DeleteDrugAsync(int drugId)
    {
        var deleted = await _drugRepository.DeleteAsync(drugId);
        if (!deleted)
        {
            return ApiResponse<bool>.FailureResult($"Drug with ID {drugId} was not found.");
        }
        return ApiResponse<bool>.SuccessResult(true, "Drug deleted successfully.");
    }

    public async Task<ApiResponse<StockCheckResultDto>> CheckAvailabilityAsync(DeductStockRequestDto request)
    {
        var result = new StockCheckResultDto { IsAvailable = true };
        if (request?.Items == null || !request.Items.Any())
        {
            result.IsAvailable = false;
            result.OutOfStockItems.Add("No items provided.");
            return ApiResponse<StockCheckResultDto>.SuccessResult(result);
        }

        // Aggregate quantities for duplicate DrugIds in the same request
        var aggregatedItems = request.Items
            .GroupBy(i => i.DrugId)
            .Select(g => new { DrugId = g.Key, TotalQuantity = g.Sum(x => x.Quantity) })
            .ToList();

        foreach (var item in aggregatedItems)
        {
            var drug = await _drugRepository.GetByIdAsync(item.DrugId);
            if (drug == null || !drug.IsAvailable || drug.Quantity < item.TotalQuantity || drug.ExpiryDate <= DateTime.UtcNow)
            {
                result.IsAvailable = false;
                result.OutOfStockItems.Add(
                    drug == null
                        ? $"Drug ID {item.DrugId} does not exist."
                        : $"{drug.DrugName}: requested {item.TotalQuantity}, available {drug.Quantity} (Available: {drug.IsAvailable}, Expiry: {drug.ExpiryDate:yyyy-MM-dd}).");
            }
        }

        return ApiResponse<StockCheckResultDto>.SuccessResult(result);
    }

    public async Task<ApiResponse<DeductStockResultDto>> DeductStockAsync(DeductStockRequestDto request)
    {
        if (request?.Items == null || !request.Items.Any())
        {
            return ApiResponse<DeductStockResultDto>.FailureResult("No items provided for stock deduction.");
        }

        if (request.Items.Any(i => i.DrugId <= 0 || i.Quantity <= 0))
        {
            return ApiResponse<DeductStockResultDto>.FailureResult("All items must have a valid DrugId and quantity strictly greater than zero.");
        }

        // Aggregate duplicate DrugIds and sort ascending to prevent multi-drug deadlocks
        var aggregated = request.Items
            .GroupBy(i => i.DrugId)
            .Select(g => new { DrugId = g.Key, TotalQuantity = g.Sum(x => x.Quantity) })
            .OrderBy(x => x.DrugId)
            .ToList();

        ApiResponse<DeductStockResultDto>? result = null;
        try
        {
            await _drugRepository.ExecuteInTransactionAsync(async () =>
            {
                // OrderId-based idempotency: if active allocations already exist for this OrderId, return them
                if (request.OrderId.HasValue && request.OrderId.Value > 0)
                {
                    var existingAllocations = await _drugRepository.GetAllocationsByOrderIdAsync(request.OrderId.Value);
                    var activeAllocations = existingAllocations.Where(a => !a.IsRestored).ToList();
                    if (activeAllocations.Count > 0)
                    {
                        var existingCosts = BuildCostSummaryFromAllocations(activeAllocations);
                        result = ApiResponse<DeductStockResultDto>.SuccessResult(
                            new DeductStockResultDto { OrderId = request.OrderId, DrugCosts = existingCosts },
                            "Stock already allocated for this order.");
                        return;
                    }
                }

                // Pre-check all items and FIFO batch availability so non-relational InMemory runs are also atomic
                var plannedDeductions = new List<(int DrugId, int TotalQuantity, List<(StockBatch Batch, int Take)> Batches)>();
                var preCheckErrors = new List<string>();
                foreach (var item in aggregated)
                {
                    var drug = await _drugRepository.GetByIdAsync(item.DrugId);
                    if (drug == null)
                    {
                        preCheckErrors.Add($"Drug with ID {item.DrugId} was not found.");
                        continue;
                    }
                    if (drug.ExpiryDate <= DateTime.UtcNow)
                    {
                        preCheckErrors.Add($"Drug '{drug.DrugName}' has expired ({drug.ExpiryDate:yyyy-MM-dd}).");
                        continue;
                    }
                    if (!drug.IsAvailable || drug.Quantity < item.TotalQuantity)
                    {
                        preCheckErrors.Add($"Insufficient stock for '{drug.DrugName}'. Requested: {item.TotalQuantity}, Available: {drug.Quantity}.");
                        continue;
                    }

                    var batches = await _drugRepository.GetAvailableBatchesFifoAsync(item.DrugId);
                    int remaining = item.TotalQuantity;
                    var takes = new List<(StockBatch Batch, int Take)>();
                    foreach (var batch in batches)
                    {
                        if (remaining <= 0) break;
                        int take = Math.Min(batch.RemainingQuantity, remaining);
                        if (take > 0)
                        {
                            takes.Add((batch, take));
                            remaining -= take;
                        }
                    }

                    if (remaining > 0)
                    {
                        preCheckErrors.Add($"Insufficient batch stock for '{drug.DrugName}'. Short by {remaining} unit(s).");
                        continue;
                    }

                    plannedDeductions.Add((item.DrugId, item.TotalQuantity, takes));
                }

                if (preCheckErrors.Count > 0)
                {
                    result = ApiResponse<DeductStockResultDto>.FailureResult(
                        "Cannot deduct stock. Some items are unavailable, expired, or have insufficient stock.",
                        preCheckErrors);
                    return;
                }

                var allocationsToAdd = new List<OrderBatchAllocation>();
                var drugCosts = new List<DeductedDrugCostDto>();

                foreach (var plan in plannedDeductions)
                {
                    if (!await _drugRepository.TryDeductDrugStockAtomicAsync(plan.DrugId, plan.TotalQuantity))
                    {
                        throw new InvalidOperationException($"Concurrent stock deduction failed for Drug ID {plan.DrugId} due to insufficient available stock.");
                    }

                    decimal knownCost = 0m;
                    bool hasUnknownCost = false;

                    foreach (var (batch, take) in plan.Batches)
                    {
                        if (!await _drugRepository.TryDeductBatchAtomicAsync(batch.StockBatchId, take))
                        {
                            throw new InvalidOperationException($"Concurrent batch deduction failed for StockBatch ID {batch.StockBatchId}.");
                        }

                        if (batch.PurchasePrice.HasValue)
                        {
                            knownCost += take * batch.PurchasePrice.Value;
                        }
                        else
                        {
                            hasUnknownCost = true;
                        }

                        if (request.OrderId.HasValue && request.OrderId.Value > 0)
                        {
                            allocationsToAdd.Add(new OrderBatchAllocation
                            {
                                OrderId = request.OrderId.Value,
                                DrugId = plan.DrugId,
                                StockBatchId = batch.StockBatchId,
                                InventoryId = batch.InventoryId,
                                AllocatedQuantity = take,
                                PurchasePrice = batch.PurchasePrice,
                                IsRestored = false,
                                CreatedDate = DateTime.UtcNow
                            });
                        }
                    }

                    decimal? totalCost = hasUnknownCost ? null : knownCost;
                    decimal? unitCost = totalCost.HasValue && plan.TotalQuantity > 0
                        ? Math.Round(totalCost.Value / plan.TotalQuantity, 4, MidpointRounding.AwayFromZero)
                        : null;

                    drugCosts.Add(new DeductedDrugCostDto
                    {
                        DrugId = plan.DrugId,
                        Quantity = plan.TotalQuantity,
                        TotalCost = totalCost,
                        UnitCost = unitCost,
                        HasUnknownCost = hasUnknownCost
                    });
                }

                if (allocationsToAdd.Count > 0)
                {
                    await _drugRepository.AddOrderBatchAllocationsAsync(allocationsToAdd);
                }

                result = ApiResponse<DeductStockResultDto>.SuccessResult(
                    new DeductStockResultDto { OrderId = request.OrderId, DrugCosts = drugCosts },
                    "Stock deducted successfully.");
            });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Atomic stock deduction rejected.");
            return ApiResponse<DeductStockResultDto>.FailureResult(
                "Cannot deduct stock. Insufficient stock or concurrent update conflict.",
                new List<string> { ex.Message });
        }

        return result ?? ApiResponse<DeductStockResultDto>.FailureResult("Stock deduction failed.");
    }

    private static List<DeductedDrugCostDto> BuildCostSummaryFromAllocations(List<OrderBatchAllocation> allocations)
    {
        return allocations
            .GroupBy(a => a.DrugId)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                int qty = g.Sum(a => a.AllocatedQuantity);
                bool hasUnknown = g.Any(a => !a.PurchasePrice.HasValue);
                decimal? totalCost = hasUnknown ? null : g.Sum(a => a.AllocatedQuantity * a.PurchasePrice!.Value);
                decimal? unitCost = totalCost.HasValue && qty > 0
                    ? Math.Round(totalCost.Value / qty, 4, MidpointRounding.AwayFromZero)
                    : null;

                return new DeductedDrugCostDto
                {
                    DrugId = g.Key,
                    Quantity = qty,
                    TotalCost = totalCost,
                    UnitCost = unitCost,
                    HasUnknownCost = hasUnknown
                };
            })
            .ToList();
    }

    public async Task<ApiResponse<bool>> RestoreStockAsync(DeductStockRequestDto request)
    {
        if (request == null || (!request.OrderId.HasValue && (request.Items == null || !request.Items.Any())))
        {
            return ApiResponse<bool>.FailureResult("No items or OrderId provided for stock restoration.");
        }

        if (request.Items != null && request.Items.Any(i => i.DrugId <= 0 || i.Quantity <= 0))
        {
            return ApiResponse<bool>.FailureResult("All items must have a valid DrugId and quantity strictly greater than zero.");
        }

        var aggregated = (request.Items ?? new List<DeductStockItemDto>())
            .GroupBy(i => i.DrugId)
            .Select(g => new { DrugId = g.Key, TotalQuantity = g.Sum(x => x.Quantity) })
            .OrderBy(x => x.DrugId)
            .ToList();

        ApiResponse<bool>? result = null;
        await _drugRepository.ExecuteInTransactionAsync(async () =>
        {
            if (request.OrderId.HasValue && request.OrderId.Value > 0)
            {
                var allocations = await _drugRepository.GetAllocationsByOrderIdAsync(request.OrderId.Value);
                if (allocations.Count > 0)
                {
                    var pendingRestorations = allocations.Where(a => !a.IsRestored).ToList();
                    if (pendingRestorations.Count == 0)
                    {
                        result = ApiResponse<bool>.SuccessResult(true, "Stock already restored for this order.");
                        return;
                    }

                    foreach (var alloc in pendingRestorations.OrderBy(a => a.DrugId).ThenBy(a => a.StockBatchId))
                    {
                        await _drugRepository.TryRestoreBatchAtomicAsync(alloc.StockBatchId, alloc.AllocatedQuantity);
                        alloc.IsRestored = true;
                        alloc.RestoredDate = DateTime.UtcNow;
                    }

                    foreach (var drugGroup in pendingRestorations.GroupBy(a => a.DrugId).OrderBy(g => g.Key))
                    {
                        await _drugRepository.TryIncrementDrugStockAtomicAsync(drugGroup.Key, drugGroup.Sum(x => x.AllocatedQuantity));
                    }

                    await _drugRepository.SaveChangesAsync();
                    result = ApiResponse<bool>.SuccessResult(true, "Stock restored to original batches successfully.");
                    return;
                }
            }

            if (aggregated.Count == 0)
            {
                result = ApiResponse<bool>.FailureResult("No batch allocations or items found to restore.");
                return;
            }

            var drugs = (await _drugRepository.GetByIdsAsync(aggregated.Select(a => a.DrugId)))
                .ToDictionary(d => d.DrugId);

            // Fail atomically if any Drug record is missing — never report success when a drug is missing
            var missingDrugIds = aggregated
                .Where(a => !drugs.ContainsKey(a.DrugId))
                .Select(a => a.DrugId)
                .ToList();

            if (missingDrugIds.Count > 0)
            {
                _logger.LogWarning("Stock restoration aborted. Missing Drug IDs: {MissingDrugIds}", string.Join(", ", missingDrugIds));
                result = ApiResponse<bool>.FailureResult(
                    $"Cannot restore stock: Drug ID(s) {string.Join(", ", missingDrugIds)} not found.");
                return;
            }

            foreach (var item in aggregated)
            {
                await _drugRepository.TryIncrementDrugStockAtomicAsync(item.DrugId, item.TotalQuantity);
            }

            result = ApiResponse<bool>.SuccessResult(true, "Stock restored successfully.");
        });

        return result ?? ApiResponse<bool>.FailureResult("Stock restoration failed.");
    }

    private static DrugDto MapToDto(Drug drug, decimal? latestPurchasePrice = null) => new()
    {
        DrugId = drug.DrugId,
        DrugName = drug.DrugName,
        Description = drug.Description,
        Price = drug.Price,
        LatestPurchasePrice = latestPurchasePrice,
        ManufacturingDate = drug.ManufacturingDate,
        ExpiryDate = drug.ExpiryDate,
        Quantity = drug.Quantity,
        MinimumStockQuantity = drug.MinimumStockQuantity,
        IsAvailable = drug.IsAvailable
    };
}

public interface ISupplierService
{
    Task<ApiResponse<IEnumerable<SupplierDto>>> GetAllSuppliersAsync();
    Task<ApiResponse<SupplierDto>> GetSupplierByIdAsync(int supplierId);
    Task<ApiResponse<SupplierDto>> CreateSupplierAsync(CreateSupplierDto dto);
    Task<ApiResponse<SupplierDto>> UpdateSupplierAsync(int supplierId, UpdateSupplierDto dto);
    Task<ApiResponse<bool>> DeleteSupplierAsync(int supplierId);
}

public class SupplierService : ISupplierService
{
    private readonly ISupplierRepository _supplierRepository;

    public SupplierService(ISupplierRepository supplierRepository)
    {
        _supplierRepository = supplierRepository;
    }

    public async Task<ApiResponse<IEnumerable<SupplierDto>>> GetAllSuppliersAsync()
    {
        var suppliers = await _supplierRepository.GetAllAsync();
        var dtos = suppliers.Select(MapToDto);
        return ApiResponse<IEnumerable<SupplierDto>>.SuccessResult(dtos, "Suppliers retrieved successfully.");
    }

    public async Task<ApiResponse<SupplierDto>> GetSupplierByIdAsync(int supplierId)
    {
        var supplier = await _supplierRepository.GetByIdAsync(supplierId);
        if (supplier == null)
        {
            return ApiResponse<SupplierDto>.FailureResult($"Supplier with ID {supplierId} not found.");
        }
        return ApiResponse<SupplierDto>.SuccessResult(MapToDto(supplier));
    }

    public async Task<ApiResponse<SupplierDto>> CreateSupplierAsync(CreateSupplierDto dto)
    {
        if (!ValidPhoneNumberAttribute.IsValidPhoneNumber(dto.PhoneNumber, out var phoneError))
        {
            return ApiResponse<SupplierDto>.FailureResult(phoneError);
        }

        var supplier = new Supplier
        {
            SupplierName = dto.SupplierName.Trim(),
            Email = dto.Email.Trim().ToLower(),
            PhoneNumber = dto.PhoneNumber.Trim(),
            Address = dto.Address.Trim()
        };

        var created = await _supplierRepository.AddAsync(supplier);
        return ApiResponse<SupplierDto>.SuccessResult(MapToDto(created), "Supplier added successfully.");
    }

    public async Task<ApiResponse<SupplierDto>> UpdateSupplierAsync(int supplierId, UpdateSupplierDto dto)
    {
        var supplier = await _supplierRepository.GetByIdAsync(supplierId);
        if (supplier == null)
        {
            return ApiResponse<SupplierDto>.FailureResult($"Supplier with ID {supplierId} not found.");
        }

        if (!ValidPhoneNumberAttribute.IsValidPhoneNumber(dto.PhoneNumber, out var phoneError))
        {
            return ApiResponse<SupplierDto>.FailureResult(phoneError);
        }

        supplier.SupplierName = dto.SupplierName.Trim();
        supplier.Email = dto.Email.Trim().ToLower();
        supplier.PhoneNumber = dto.PhoneNumber.Trim();
        supplier.Address = dto.Address.Trim();

        await _supplierRepository.UpdateAsync(supplier);
        return ApiResponse<SupplierDto>.SuccessResult(MapToDto(supplier), "Supplier updated successfully.");
    }

    public async Task<ApiResponse<bool>> DeleteSupplierAsync(int supplierId)
    {
        var deleted = await _supplierRepository.DeleteAsync(supplierId);
        if (!deleted)
        {
            return ApiResponse<bool>.FailureResult($"Supplier with ID {supplierId} not found.");
        }
        return ApiResponse<bool>.SuccessResult(true, "Supplier deleted successfully.");
    }

    private static SupplierDto MapToDto(Supplier supplier) => new()
    {
        SupplierId = supplier.SupplierId,
        SupplierName = supplier.SupplierName,
        Email = supplier.Email,
        PhoneNumber = supplier.PhoneNumber,
        Address = supplier.Address
    };
}

public interface IInventoryService
{
    Task<ApiResponse<IEnumerable<InventoryDto>>> GetAllInventoryAsync();
    Task<ApiResponse<InventoryDto>> GetInventoryByIdAsync(int inventoryId);
    Task<ApiResponse<InventoryDto>> AddInventoryStockAsync(CreateInventoryStockDto dto);
}

public class InventoryServiceClass : IInventoryService
{
    private readonly IInventoryRepository _inventoryRepository;
    private readonly IDrugRepository _drugRepository;
    private readonly ISupplierRepository _supplierRepository;
    private readonly ILogger<InventoryServiceClass> _logger;

    public InventoryServiceClass(
        IInventoryRepository inventoryRepository,
        IDrugRepository drugRepository,
        ISupplierRepository supplierRepository,
        ILogger<InventoryServiceClass> logger)
    {
        _inventoryRepository = inventoryRepository;
        _drugRepository = drugRepository;
        _supplierRepository = supplierRepository;
        _logger = logger;
    }

    public async Task<ApiResponse<IEnumerable<InventoryDto>>> GetAllInventoryAsync()
    {
        try
        {
            var records = await _inventoryRepository.GetAllWithDetailsAsync();
            var dtos = records.Select(MapInventoryToDto).ToList();
            return ApiResponse<IEnumerable<InventoryDto>>.SuccessResult(dtos, "Inventory records retrieved.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database error occurred while retrieving inventory records.");
            throw;
        }
    }

    public async Task<ApiResponse<InventoryDto>> GetInventoryByIdAsync(int inventoryId)
    {
        try
        {
            var record = await _inventoryRepository.GetByIdAsync(inventoryId);
            if (record == null)
            {
                return ApiResponse<InventoryDto>.FailureResult($"Inventory record with ID {inventoryId} was not found.");
            }
            return ApiResponse<InventoryDto>.SuccessResult(MapInventoryToDto(record));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database error occurred while retrieving inventory record {InventoryId}.", inventoryId);
            throw;
        }
    }

    public async Task<ApiResponse<InventoryDto>> AddInventoryStockAsync(CreateInventoryStockDto dto)
    {
        if (dto.SupplierId <= 0)
        {
            return ApiResponse<InventoryDto>.FailureResult("SupplierId must be greater than zero.");
        }

        if (dto.DrugId <= 0)
        {
            return ApiResponse<InventoryDto>.FailureResult("DrugId must be greater than zero.");
        }

        if (dto.PurchasePrice <= 0)
        {
            return ApiResponse<InventoryDto>.FailureResult("PurchasePrice must be greater than zero.");
        }

        if (dto.QuantitySupplied <= 0)
        {
            return ApiResponse<InventoryDto>.FailureResult("QuantitySupplied must be greater than zero.");
        }

        var supplier = await _supplierRepository.GetByIdAsync(dto.SupplierId);
        if (supplier == null)
        {
            return ApiResponse<InventoryDto>.FailureResult($"Supplier with ID {dto.SupplierId} was not found.");
        }

        var drug = await _drugRepository.GetByIdAsync(dto.DrugId);
        if (drug == null)
        {
            return ApiResponse<InventoryDto>.FailureResult($"Drug with ID {dto.DrugId} was not found.");
        }

        if ((long)drug.Quantity + dto.QuantitySupplied > int.MaxValue)
        {
            return ApiResponse<InventoryDto>.FailureResult("Resulting stock quantity exceeds maximum allowed limit.");
        }

        var supplyDate = dto.SupplyDate.HasValue && dto.SupplyDate.Value != default
            ? dto.SupplyDate.Value
            : DateTime.UtcNow;

        var inventory = new Inventory
        {
            SupplierId = dto.SupplierId,
            DrugId = dto.DrugId,
            PurchasePrice = dto.PurchasePrice,
            QuantitySupplied = dto.QuantitySupplied,
            SupplyDate = supplyDate
        };

        var batch = new StockBatch
        {
            DrugId = dto.DrugId,
            PurchasePrice = dto.PurchasePrice,
            InitialQuantity = dto.QuantitySupplied,
            RemainingQuantity = dto.QuantitySupplied,
            SupplyDate = supplyDate,
            IsOpeningStock = false
        };

        try
        {
            var created = await _inventoryRepository.AddStockAtomicAsync(inventory, batch, dto.DrugId, dto.QuantitySupplied);

            var responseDto = new InventoryDto
            {
                InventoryId = created.InventoryId,
                SupplierId = created.SupplierId,
                SupplierName = supplier.SupplierName,
                DrugId = created.DrugId,
                DrugName = drug.DrugName,
                PurchasePrice = created.PurchasePrice,
                QuantitySupplied = created.QuantitySupplied,
                SupplyDate = created.SupplyDate
            };

            return ApiResponse<InventoryDto>.SuccessResult(responseDto, "Stock added to inventory and drug quantity updated.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database error occurred while adding inward inventory stock for DrugId {DrugId}, SupplierId {SupplierId}.",
                dto.DrugId, dto.SupplierId);
            throw;
        }
    }

    private static InventoryDto MapInventoryToDto(Inventory i) => new()
    {
        InventoryId = i.InventoryId,
        SupplierId = i.SupplierId,
        SupplierName = i.Supplier?.SupplierName ?? "Unknown",
        DrugId = i.DrugId,
        DrugName = i.Drug?.DrugName ?? "Unknown",
        PurchasePrice = i.PurchasePrice,
        QuantitySupplied = i.QuantitySupplied,
        SupplyDate = i.SupplyDate
    };
}
