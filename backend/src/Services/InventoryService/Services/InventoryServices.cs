using Common;
using InventoryService.DTOs;
using InventoryService.Models;
using InventoryService.Repositories;
using Microsoft.Extensions.Logging;

namespace InventoryService.Services;

public interface IDrugService
{
    Task<IEnumerable<DrugDto>> GetAllDrugsAsync();
    Task<DrugDto?> GetDrugByIdAsync(int drugId);
    Task<IEnumerable<DrugDto>> GetLowStockDrugsAsync();
    Task<IEnumerable<DrugDto>> GetExpiredDrugsAsync();
    Task<IEnumerable<DrugDto>> SearchDrugsAsync(string? drugName);
    Task<(DrugDto? Data, string? ErrorMessage, List<string>? Errors)> CreateDrugAsync(CreateDrugDto dto);
    Task<(DrugDto? Data, bool IsNotFound, string? ErrorMessage, List<string>? Errors)> UpdateDrugAsync(int drugId, UpdateDrugDto dto);
    Task<bool> DeleteDrugAsync(int drugId);
    Task<StockCheckResultDto> CheckAvailabilityAsync(DeductStockRequestDto request);
    Task<(DeductStockResultDto? Data, string? ErrorMessage, List<string>? Errors)> DeductStockAsync(DeductStockRequestDto request);
    Task<(bool Success, string? ErrorMessage)> RestoreStockAsync(DeductStockRequestDto request);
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

    public async Task<IEnumerable<DrugDto>> GetAllDrugsAsync()
    {
        var drugs = await _drugRepository.GetAllAsync();
        var latestPrices = await _drugRepository.GetLatestPurchasePricesAsync();
        return drugs.Select(d => MapToDto(d, latestPrices.TryGetValue(d.DrugId, out var p) ? p : null));
    }

    public async Task<DrugDto?> GetDrugByIdAsync(int drugId)
    {
        var drug = await _drugRepository.GetByIdAsync(drugId);
        if (drug == null)
        {
            return null;
        }
        var latestPrice = await _drugRepository.GetLatestPurchasePriceAsync(drugId);
        return MapToDto(drug, latestPrice);
    }

    public async Task<IEnumerable<DrugDto>> GetLowStockDrugsAsync()
    {
        var drugs = await _drugRepository.GetLowStockAsync();
        return drugs.Select(d => MapToDto(d));
    }

    public async Task<IEnumerable<DrugDto>> GetExpiredDrugsAsync()
    {
        var drugs = await _drugRepository.GetExpiredAsync();
        return drugs.Select(d => MapToDto(d));
    }

    public async Task<IEnumerable<DrugDto>> SearchDrugsAsync(string? drugName)
    {
        var drugs = await _drugRepository.SearchAsync(drugName);
        return drugs.Select(d => MapToDto(d));
    }

    public async Task<(DrugDto? Data, string? ErrorMessage, List<string>? Errors)> CreateDrugAsync(CreateDrugDto dto)
    {
        if (dto == null)
        {
            return (null, "Drug request cannot be null.", null);
        }

        var validationErrors = new List<string>();
        DrugValidationHelper.ValidateDrugName(dto.DrugName, validationErrors);
        validationErrors.AddRange(DrugValidationHelper.Validate(
            dto.Price,
            dto.Quantity,
            dto.MinimumStockQuantity,
            dto.ManufacturingDate,
            dto.ExpiryDate));
        if (validationErrors.Count > 0)
        {
            return (null, validationErrors[0], validationErrors);
        }

        var drugName = dto.DrugName.Trim();
        if (await _drugRepository.ExistsByNameAsync(drugName))
        {
            return (null, $"A drug with the name '{drugName}' already exists.", new List<string> { "Duplicate drug name is not allowed." });
        }

        var drug = new Drug
        {
            DrugName = drugName,
            Description = dto.Description?.Trim(),
            Price = Math.Round(dto.Price, 2, MidpointRounding.AwayFromZero),
            ManufacturingDate = dto.ManufacturingDate,
            ExpiryDate = dto.ExpiryDate,
            Quantity = dto.Quantity,
            MinimumStockQuantity = dto.MinimumStockQuantity,
            IsAvailable = dto.IsAvailable && dto.Quantity > 0,
            CreatedDate = DateTime.UtcNow
        };

        var created = await _drugRepository.AddAsync(drug);

        return (MapToDto(created), null, null);
    }

    public async Task<(DrugDto? Data, bool IsNotFound, string? ErrorMessage, List<string>? Errors)> UpdateDrugAsync(int drugId, UpdateDrugDto dto)
    {
        if (drugId <= 0)
        {
            return (null, false, "Drug ID must be greater than zero.", null);
        }

        if (dto == null)
        {
            return (null, false, "Drug update request cannot be null.", null);
        }

        var drug = await _drugRepository.GetByIdAsync(drugId);
        if (drug == null)
        {
            return (null, true, $"Drug with ID {drugId} was not found.", null);
        }

        var validationErrors = new List<string>();
        DrugValidationHelper.ValidateDrugName(dto.DrugName, validationErrors);
        validationErrors.AddRange(DrugValidationHelper.Validate(
            dto.Price,
            dto.Quantity,
            dto.MinimumStockQuantity,
            dto.ManufacturingDate,
            dto.ExpiryDate));
        if (validationErrors.Count > 0)
        {
            return (null, false, validationErrors[0], validationErrors);
        }

        var drugName = dto.DrugName.Trim();
        if (await _drugRepository.ExistsByNameAsync(drugName, excludeDrugId: drugId))
        {
            return (null, false, $"A drug with the name '{drugName}' already exists.", new List<string> { "Duplicate drug name is not allowed." });
        }

        var latestPurchasePrice = await _drugRepository.GetLatestPurchasePriceAsync(drugId);
        if (latestPurchasePrice.HasValue && dto.Price < latestPurchasePrice.Value)
        {
            var priceError = $"Selling price ({dto.Price:F2}) cannot be lower than the latest purchase price ({latestPurchasePrice.Value:F2}).";
            return (null, false, priceError, new List<string> { priceError });
        }

        drug.DrugName = drugName;
        drug.Description = dto.Description?.Trim();
        drug.Price = Math.Round(dto.Price, 2, MidpointRounding.AwayFromZero);
        drug.ManufacturingDate = dto.ManufacturingDate;
        drug.ExpiryDate = dto.ExpiryDate;
        drug.Quantity = dto.Quantity;
        drug.MinimumStockQuantity = dto.MinimumStockQuantity;
        drug.IsAvailable = dto.IsAvailable && dto.Quantity > 0;
        drug.UpdatedDate = DateTime.UtcNow;

        await _drugRepository.UpdateAsync(drug);
        return (MapToDto(drug, latestPurchasePrice), false, null, null);
    }

    public async Task<bool> DeleteDrugAsync(int drugId)
    {
        return await _drugRepository.DeleteAsync(drugId);
    }

    public async Task<StockCheckResultDto> CheckAvailabilityAsync(DeductStockRequestDto request)
    {
        var result = new StockCheckResultDto { IsAvailable = true };
        if (request?.Items == null || !request.Items.Any())
        {
            result.IsAvailable = false;
            result.OutOfStockItems.Add("No items provided.");
            return result;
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

        return result;
    }

    public async Task<(DeductStockResultDto? Data, string? ErrorMessage, List<string>? Errors)> DeductStockAsync(DeductStockRequestDto request)
    {
        if (request?.Items == null || !request.Items.Any())
        {
            return (null, "No items provided for stock deduction.", null);
        }

        if (request.Items.Any(i => i.DrugId <= 0 || i.Quantity <= 0))
        {
            return (null, "All items must have a valid DrugId and quantity strictly greater than zero.", null);
        }

        // Aggregate duplicate DrugIds and sort ascending to prevent multi-drug deadlocks
        var aggregated = request.Items
            .GroupBy(i => i.DrugId)
            .Select(g => new { DrugId = g.Key, TotalQuantity = g.Sum(x => x.Quantity) })
            .OrderBy(x => x.DrugId)
            .ToList();

        (DeductStockResultDto? Data, string? ErrorMessage, List<string>? Errors)? result = null;
        try
        {
            await _drugRepository.ExecuteInTransactionAsync(async () =>
            {
                // Pre-check all items so non-relational InMemory runs are also atomic
                var plannedDeductions = new List<(int DrugId, int TotalQuantity)>();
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

                    plannedDeductions.Add((item.DrugId, item.TotalQuantity));
                }

                if (preCheckErrors.Count > 0)
                {
                    result = (null,
                        "Cannot deduct stock. Some items are unavailable, expired, or have insufficient stock.",
                        preCheckErrors);
                    return;
                }

                var latestPrices = await _drugRepository.GetLatestPurchasePricesAsync();
                var drugCosts = new List<DeductedDrugCostDto>();

                foreach (var plan in plannedDeductions)
                {
                    if (!await _drugRepository.TryDeductDrugStockAtomicAsync(plan.DrugId, plan.TotalQuantity))
                    {
                        throw new InvalidOperationException($"Concurrent stock deduction failed for Drug ID {plan.DrugId} due to insufficient available stock.");
                    }

                    bool hasPrice = latestPrices.TryGetValue(plan.DrugId, out var purchasePrice);
                    decimal? unitCost = hasPrice ? purchasePrice : null;
                    decimal? totalCost = hasPrice ? Math.Round(purchasePrice * plan.TotalQuantity, 2, MidpointRounding.AwayFromZero) : null;

                    drugCosts.Add(new DeductedDrugCostDto
                    {
                        DrugId = plan.DrugId,
                        Quantity = plan.TotalQuantity,
                        TotalCost = totalCost,
                        UnitCost = unitCost,
                        HasUnknownCost = !hasPrice
                    });
                }

                result = (new DeductStockResultDto { OrderId = request.OrderId, DrugCosts = drugCosts }, null, null);
            });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Atomic stock deduction rejected.");
            return (null,
                "Cannot deduct stock. Insufficient stock or concurrent update conflict.",
                new List<string> { ex.Message });
        }

        return result ?? (null, "Stock deduction failed.", null);
    }

    public async Task<(bool Success, string? ErrorMessage)> RestoreStockAsync(DeductStockRequestDto request)
    {
        if (request == null || (!request.OrderId.HasValue && (request.Items == null || !request.Items.Any())))
        {
            return (false, "No items or OrderId provided for stock restoration.");
        }

        if (request.Items != null && request.Items.Any(i => i.DrugId <= 0 || i.Quantity <= 0))
        {
            return (false, "All items must have a valid DrugId and quantity strictly greater than zero.");
        }

        var aggregated = (request.Items ?? new List<DeductStockItemDto>())
            .GroupBy(i => i.DrugId)
            .Select(g => new { DrugId = g.Key, TotalQuantity = g.Sum(x => x.Quantity) })
            .OrderBy(x => x.DrugId)
            .ToList();

        (bool Success, string? ErrorMessage)? result = null;
        await _drugRepository.ExecuteInTransactionAsync(async () =>
        {
            if (aggregated.Count == 0)
            {
                result = (false, "No items found to restore.");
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
                result = (false, $"Cannot restore stock: Drug ID(s) {string.Join(", ", missingDrugIds)} not found.");
                return;
            }

            foreach (var item in aggregated)
            {
                await _drugRepository.TryIncrementDrugStockAtomicAsync(item.DrugId, item.TotalQuantity);
            }

            result = (true, null);
        });

        return result ?? (false, "Stock restoration failed.");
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
    Task<IEnumerable<SupplierDto>> GetAllSuppliersAsync();
    Task<SupplierDto?> GetSupplierByIdAsync(int supplierId);
    Task<(SupplierDto? Data, string? ErrorMessage)> CreateSupplierAsync(CreateSupplierDto dto);
    Task<(SupplierDto? Data, bool IsNotFound, string? ErrorMessage)> UpdateSupplierAsync(int supplierId, UpdateSupplierDto dto);
    Task<bool> DeleteSupplierAsync(int supplierId);
}

public class SupplierService : ISupplierService
{
    private readonly ISupplierRepository _supplierRepository;

    public SupplierService(ISupplierRepository supplierRepository)
    {
        _supplierRepository = supplierRepository;
    }

    public async Task<IEnumerable<SupplierDto>> GetAllSuppliersAsync()
    {
        var suppliers = await _supplierRepository.GetAllAsync();
        return suppliers.Select(MapToDto);
    }

    public async Task<SupplierDto?> GetSupplierByIdAsync(int supplierId)
    {
        var supplier = await _supplierRepository.GetByIdAsync(supplierId);
        return supplier == null ? null : MapToDto(supplier);
    }

    public async Task<(SupplierDto? Data, string? ErrorMessage)> CreateSupplierAsync(CreateSupplierDto dto)
    {
        if (!TryValidateSupplierInput(dto, out var normalizedName, out var normalizedEmail, out var normalizedAddress, out var error))
        {
            return (null, error);
        }

        if (await _supplierRepository.ExistsByNameOrEmailAsync(normalizedName, normalizedEmail))
        {
            return (null, "A supplier with this name or email already exists.");
        }

        var supplier = new Supplier
        {
            SupplierName = normalizedName,
            Email = normalizedEmail,
            PhoneNumber = dto.PhoneNumber.Trim(),
            Address = normalizedAddress
        };

        var created = await _supplierRepository.AddAsync(supplier);
        return (MapToDto(created), null);
    }

    public async Task<(SupplierDto? Data, bool IsNotFound, string? ErrorMessage)> UpdateSupplierAsync(int supplierId, UpdateSupplierDto dto)
    {
        if (supplierId <= 0)
        {
            return (null, false, "Supplier ID must be greater than zero.");
        }

        var supplier = await _supplierRepository.GetByIdAsync(supplierId);
        if (supplier == null)
        {
            return (null, true, $"Supplier with ID {supplierId} not found.");
        }

        if (!TryValidateSupplierInput(dto, out var normalizedName, out var normalizedEmail, out var normalizedAddress, out var error))
        {
            return (null, false, error);
        }

        if (await _supplierRepository.ExistsByNameOrEmailAsync(normalizedName, normalizedEmail, excludeSupplierId: supplierId))
        {
            return (null, false, "A supplier with this name or email already exists.");
        }

        supplier.SupplierName = normalizedName;
        supplier.Email = normalizedEmail;
        supplier.PhoneNumber = dto.PhoneNumber.Trim();
        supplier.Address = normalizedAddress;

        await _supplierRepository.UpdateAsync(supplier);
        return (MapToDto(supplier), false, null);
    }

    private static bool TryValidateSupplierInput(
        CreateSupplierDto? dto,
        out string normalizedName,
        out string normalizedEmail,
        out string normalizedAddress,
        out string error)
    {
        normalizedName = string.Empty;
        normalizedEmail = string.Empty;
        normalizedAddress = string.Empty;

        if (dto == null)
        {
            error = "Supplier request cannot be null.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(dto.SupplierName))
        {
            error = "Supplier name is required.";
            return false;
        }

        normalizedName = dto.SupplierName.Trim();
        if (normalizedName.Length < 2 || normalizedName.Length > 150)
        {
            error = "Supplier name must be between 2 and 150 characters.";
            return false;
        }

        if (normalizedName.Contains("  ", StringComparison.Ordinal) ||
            normalizedName.Any(c => c != ' ' && !char.IsLetter(c)))
        {
            error = "Supplier name must contain only alphabetic letters and single spaces.";
            return false;
        }

        if (!ValidEmailFormatAttribute.IsValidStrictEmail(dto.Email, out normalizedEmail, out var emailError))
        {
            error = emailError;
            return false;
        }

        if (!ValidPhoneNumberAttribute.IsValidPhoneNumber(dto.PhoneNumber, out var phoneError))
        {
            error = phoneError;
            return false;
        }

        if (string.IsNullOrWhiteSpace(dto.Address))
        {
            error = "Address is required.";
            return false;
        }

        normalizedAddress = dto.Address.Trim();
        if (normalizedAddress.Length < 5 || normalizedAddress.Length > 300)
        {
            error = "Address must be between 5 and 300 characters.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public async Task<bool> DeleteSupplierAsync(int supplierId)
    {
        return await _supplierRepository.DeleteAsync(supplierId);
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
    Task<IEnumerable<InventoryDto>> GetAllInventoryAsync();
    Task<InventoryDto?> GetInventoryByIdAsync(int inventoryId);
    Task<(InventoryDto? Data, bool IsNotFound, string? ErrorMessage)> AddInventoryStockAsync(CreateInventoryStockDto dto);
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

    public async Task<IEnumerable<InventoryDto>> GetAllInventoryAsync()
    {
        try
        {
            var records = await _inventoryRepository.GetAllWithDetailsAsync();
            return records.Select(MapInventoryToDto).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database error occurred while retrieving inventory records.");
            throw;
        }
    }

    public async Task<InventoryDto?> GetInventoryByIdAsync(int inventoryId)
    {
        try
        {
            var record = await _inventoryRepository.GetByIdAsync(inventoryId);
            return record == null ? null : MapInventoryToDto(record);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database error occurred while retrieving inventory record {InventoryId}.", inventoryId);
            throw;
        }
    }

    public async Task<(InventoryDto? Data, bool IsNotFound, string? ErrorMessage)> AddInventoryStockAsync(CreateInventoryStockDto dto)
    {
        if (dto == null)
        {
            return (null, false, "Inventory stock request cannot be null.");
        }

        if (dto.SupplierId <= 0)
        {
            return (null, false, "SupplierId must be greater than zero.");
        }

        if (dto.DrugId <= 0)
        {
            return (null, false, "DrugId must be greater than zero.");
        }

        if (dto.PurchasePrice <= 0)
        {
            return (null, false, "PurchasePrice must be greater than zero.");
        }

        if (dto.QuantitySupplied <= 0)
        {
            return (null, false, "QuantitySupplied must be greater than zero.");
        }

        DateTime supplyDate;
        if (dto.SupplyDate.HasValue)
        {
            if (dto.SupplyDate.Value == default || dto.SupplyDate.Value.Year < 1900)
            {
                return (null, false, "Supply date is invalid.");
            }

            if (dto.SupplyDate.Value.Date > DateTime.UtcNow.Date)
            {
                return (null, false, "Supply date cannot be in the future.");
            }

            supplyDate = dto.SupplyDate.Value;
        }
        else
        {
            supplyDate = DateTime.UtcNow;
        }

        var supplier = await _supplierRepository.GetByIdAsync(dto.SupplierId);
        if (supplier == null)
        {
            return (null, true, $"Supplier with ID {dto.SupplierId} was not found.");
        }

        var drug = await _drugRepository.GetByIdAsync(dto.DrugId);
        if (drug == null)
        {
            return (null, true, $"Drug with ID {dto.DrugId} was not found.");
        }

        if ((long)drug.Quantity + dto.QuantitySupplied > int.MaxValue)
        {
            return (null, false, "Resulting stock quantity exceeds maximum allowed limit.");
        }

        var inventory = new Inventory
        {
            SupplierId = dto.SupplierId,
            DrugId = dto.DrugId,
            PurchasePrice = dto.PurchasePrice,
            QuantitySupplied = dto.QuantitySupplied,
            SupplyDate = supplyDate
        };

        try
        {
            var created = await _inventoryRepository.AddStockAtomicAsync(inventory, dto.DrugId, dto.QuantitySupplied);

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

            return (responseDto, false, null);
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
