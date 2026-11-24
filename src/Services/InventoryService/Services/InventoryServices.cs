using InventoryService.DTOs;
using InventoryService.Models;
using InventoryService.Repositories;
using Microsoft.Extensions.Logging;
using PharmacyManagement.Common.Models;

namespace InventoryService.Services;

public interface IDrugService
{
    Task<ApiResponse<IEnumerable<DrugDto>>> GetAllDrugsAsync(bool availableOnly = false);
    Task<ApiResponse<DrugDto>> GetDrugByIdAsync(int drugId);
    Task<ApiResponse<IEnumerable<DrugDto>>> GetLowStockDrugsAsync();
    Task<ApiResponse<IEnumerable<DrugDto>>> GetExpiredDrugsAsync();
    Task<ApiResponse<IEnumerable<DrugDto>>> SearchDrugsAsync(string? drugName);
    Task<ApiResponse<DrugDto>> CreateDrugAsync(CreateDrugDto dto);
    Task<ApiResponse<DrugDto>> UpdateDrugAsync(int drugId, UpdateDrugDto dto);
    Task<ApiResponse<bool>> DeleteDrugAsync(int drugId);
    Task<ApiResponse<StockCheckResultDto>> CheckAvailabilityAsync(DeductStockRequestDto request);
    Task<ApiResponse<bool>> DeductStockAsync(DeductStockRequestDto request);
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

    public async Task<ApiResponse<IEnumerable<DrugDto>>> GetAllDrugsAsync(bool availableOnly = false)
    {
        var drugs = await _drugRepository.GetAllAsync(availableOnly);
        var dtos = drugs.Select(MapToDto);
        return ApiResponse<IEnumerable<DrugDto>>.SuccessResult(dtos, "Drugs retrieved successfully.");
    }

    public async Task<ApiResponse<DrugDto>> GetDrugByIdAsync(int drugId)
    {
        var drug = await _drugRepository.GetByIdAsync(drugId);
        if (drug == null)
        {
            return ApiResponse<DrugDto>.FailureResult($"Drug with ID {drugId} was not found.");
        }
        return ApiResponse<DrugDto>.SuccessResult(MapToDto(drug));
    }

    public async Task<ApiResponse<IEnumerable<DrugDto>>> GetLowStockDrugsAsync()
    {
        var drugs = await _drugRepository.GetLowStockAsync();
        var dtos = drugs.Select(MapToDto);
        return ApiResponse<IEnumerable<DrugDto>>.SuccessResult(dtos, "Low stock medicines retrieved successfully.");
    }

    public async Task<ApiResponse<IEnumerable<DrugDto>>> GetExpiredDrugsAsync()
    {
        var drugs = await _drugRepository.GetExpiredAsync();
        var dtos = drugs.Select(MapToDto);
        return ApiResponse<IEnumerable<DrugDto>>.SuccessResult(dtos, "Expired medicines retrieved successfully.");
    }

    public async Task<ApiResponse<IEnumerable<DrugDto>>> SearchDrugsAsync(string? drugName)
    {
        var drugs = await _drugRepository.SearchAsync(drugName);
        var dtos = drugs.Select(MapToDto);
        return ApiResponse<IEnumerable<DrugDto>>.SuccessResult(dtos, "Matching drugs retrieved successfully.");
    }

    public async Task<ApiResponse<DrugDto>> CreateDrugAsync(CreateDrugDto dto)
    {
        if (dto.Price <= 0)
        {
            return ApiResponse<DrugDto>.FailureResult("Medicine price must be greater than zero.");
        }
        if (dto.Quantity < 0)
        {
            return ApiResponse<DrugDto>.FailureResult("Stock quantity cannot be negative.");
        }
        var drugName = dto.DrugName.Trim();

        var drug = new Drug
        {
            DrugName = drugName,
            Description = dto.Description?.Trim(),
            Category = dto.Category?.Trim(),
            Price = dto.Price,
            ExpiryDate = dto.ExpiryDate,
            Quantity = dto.Quantity,
            MinimumStockQuantity = dto.MinimumStockQuantity > 0 ? dto.MinimumStockQuantity : 20,
            IsAvailable = dto.IsAvailable && dto.Quantity > 0,
            CreatedDate = DateTime.UtcNow
        };

        var created = await _drugRepository.AddAsync(drug);
        return ApiResponse<DrugDto>.SuccessResult(MapToDto(created), "Drug added successfully.");
    }

    public async Task<ApiResponse<DrugDto>> UpdateDrugAsync(int drugId, UpdateDrugDto dto)
    {
        var drug = await _drugRepository.GetByIdAsync(drugId);
        if (drug == null)
        {
            return ApiResponse<DrugDto>.FailureResult($"Drug with ID {drugId} was not found.");
        }

        var drugName = dto.DrugName.Trim();

        drug.DrugName = drugName;
        drug.Description = dto.Description?.Trim();
        drug.Category = dto.Category?.Trim();
        drug.Price = dto.Price;
        drug.ExpiryDate = dto.ExpiryDate;
        drug.Quantity = dto.Quantity;
        drug.MinimumStockQuantity = dto.MinimumStockQuantity > 0 ? dto.MinimumStockQuantity : drug.MinimumStockQuantity;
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
            result.OutOfStockItems.Add("No items provided for availability check.");
            return ApiResponse<StockCheckResultDto>.SuccessResult(result);
        }

        var groupedItems = request.Items
            .GroupBy(i => i.DrugId)
            .Select(g => new { DrugId = g.Key, Quantity = g.Sum(x => x.Quantity) });

        foreach (var item in groupedItems)
        {
            var drug = await _drugRepository.GetByIdAsync(item.DrugId);
            if (drug == null || !drug.IsAvailable || drug.Quantity < item.Quantity || drug.ExpiryDate <= DateTime.UtcNow)
            {
                result.IsAvailable = false;
                result.OutOfStockItems.Add(
                    drug == null
                        ? $"Drug ID {item.DrugId} does not exist."
                        : drug.ExpiryDate <= DateTime.UtcNow
                            ? $"{drug.DrugName}: medicine expired on {drug.ExpiryDate:yyyy-MM-dd}."
                            : $"{drug.DrugName}: requested {item.Quantity}, only {drug.Quantity} in stock (Available: {drug.IsAvailable}).");
            }
        }

        return ApiResponse<StockCheckResultDto>.SuccessResult(result);
    }

    public async Task<ApiResponse<bool>> DeductStockAsync(DeductStockRequestDto request)
    {
        if (request?.Items == null || !request.Items.Any())
        {
            return ApiResponse<bool>.FailureResult("No items provided for stock deduction.");
        }

        // Validate that all item DrugIds and quantities are strictly positive
        if (request.Items.Any(i => i.DrugId <= 0 || i.Quantity <= 0))
        {
            return ApiResponse<bool>.FailureResult("DrugId and quantity to deduct must be strictly greater than zero for all items.");
        }

        // Aggregate duplicate DrugIds before validating and deducting
        var groupedItems = request.Items
            .GroupBy(i => i.DrugId)
            .Select(g => new { DrugId = g.Key, Quantity = g.Sum(x => x.Quantity) })
            .ToList();

        var drugsToUpdate = new List<Drug>();
        var errors = new List<string>();

        foreach (var item in groupedItems)
        {
            var drug = await _drugRepository.GetByIdAsync(item.DrugId);
            if (drug == null)
            {
                errors.Add($"Drug ID {item.DrugId} does not exist.");
                continue;
            }

            if (drug.ExpiryDate <= DateTime.UtcNow)
            {
                errors.Add($"Drug '{drug.DrugName}' has expired ({drug.ExpiryDate:yyyy-MM-dd}).");
                continue;
            }

            if (!drug.IsAvailable || drug.Quantity < item.Quantity)
            {
                errors.Add($"Insufficient stock for '{drug.DrugName}'. Requested: {item.Quantity}, Available: {drug.Quantity}.");
                continue;
            }

            drug.Quantity -= item.Quantity;
            if (drug.Quantity == 0)
            {
                drug.IsAvailable = false;
            }
            drug.UpdatedDate = DateTime.UtcNow;
            drugsToUpdate.Add(drug);
        }

        if (errors.Any())
        {
            return ApiResponse<bool>.FailureResult(
                "Cannot deduct stock. Some items are unavailable, expired, or have insufficient stock.",
                errors);
        }

        try
        {
            await _drugRepository.UpdateRangeAtomicAsync(drugsToUpdate);
            return ApiResponse<bool>.SuccessResult(true, "Stock deducted successfully.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database error during atomic stock deduction for {ItemCount} drug(s).", drugsToUpdate.Count);
            throw;
        }
    }

    public async Task<ApiResponse<bool>> RestoreStockAsync(DeductStockRequestDto request)
    {
        if (request?.Items == null || !request.Items.Any())
        {
            return ApiResponse<bool>.SuccessResult(true, "No items to restore.");
        }

        // Validate positive restoration DrugIds and quantities
        if (request.Items.Any(i => i.DrugId <= 0 || i.Quantity <= 0))
        {
            return ApiResponse<bool>.FailureResult("DrugId and quantity to restore must be strictly greater than zero.");
        }

        // Aggregate duplicate DrugIds before restoring
        var groupedItems = request.Items
            .GroupBy(i => i.DrugId)
            .Select(g => new { DrugId = g.Key, Quantity = g.Sum(x => x.Quantity) })
            .ToList();

        var drugsToUpdate = new List<Drug>();
        foreach (var item in groupedItems)
        {
            var drug = await _drugRepository.GetByIdAsync(item.DrugId);
            if (drug == null)
            {
                _logger.LogWarning("Stock restoration aborted because Drug ID {DrugId} was not found.", item.DrugId);
                return ApiResponse<bool>.FailureResult($"Drug with ID {item.DrugId} was not found. Stock restoration aborted.");
            }

            drug.Quantity += item.Quantity;
            drug.IsAvailable = drug.Quantity > 0 && drug.ExpiryDate > DateTime.UtcNow;
            drug.UpdatedDate = DateTime.UtcNow;
            drugsToUpdate.Add(drug);
        }

        try
        {
            await _drugRepository.UpdateRangeAtomicAsync(drugsToUpdate);
            return ApiResponse<bool>.SuccessResult(true, "Stock restored successfully.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database error during atomic stock restoration for {ItemCount} drug(s).", drugsToUpdate.Count);
            throw;
        }
    }

    private static DrugDto MapToDto(Drug drug) => new()
    {
        DrugId = drug.DrugId,
        DrugName = drug.DrugName,
        Description = drug.Description,
        Category = drug.Category,
        Price = drug.Price,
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
            var dtos = records.Select(i => new InventoryDto
            {
                InventoryId = i.InventoryId,
                SupplierId = i.SupplierId,
                SupplierName = i.Supplier?.SupplierName ?? "Unknown",
                DrugId = i.DrugId,
                DrugName = i.Drug?.DrugName ?? "Unknown",
                PurchasePrice = i.PurchasePrice,
                QuantitySupplied = i.QuantitySupplied,
                SupplyDate = i.SupplyDate
            }).ToList();

            return ApiResponse<IEnumerable<InventoryDto>>.SuccessResult(dtos, "Inventory records retrieved.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve inventory records from database.");
            throw;
        }
    }

    public async Task<ApiResponse<InventoryDto>> AddInventoryStockAsync(CreateInventoryStockDto dto)
    {
        if (dto == null)
        {
            return ApiResponse<InventoryDto>.FailureResult("Inventory inward request payload is required.");
        }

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
            return ApiResponse<InventoryDto>.FailureResult($"Supplier ID {dto.SupplierId} not found.");
        }

        var drug = await _drugRepository.GetByIdAsync(dto.DrugId);
        if (drug == null)
        {
            return ApiResponse<InventoryDto>.FailureResult($"Drug ID {dto.DrugId} not found.");
        }

        var supplyDate = dto.SupplyDate ?? DateTime.UtcNow;

        var inventory = new Inventory
        {
            SupplierId = dto.SupplierId,
            DrugId = dto.DrugId,
            PurchasePrice = dto.PurchasePrice,
            QuantitySupplied = dto.QuantitySupplied,
            SupplyDate = supplyDate
        };

        // Update drug stock & availability atomically alongside inventory insertion
        drug.Quantity += dto.QuantitySupplied;
        if (drug.Quantity > 0 && drug.ExpiryDate > DateTime.UtcNow)
        {
            drug.IsAvailable = true;
        }
        drug.UpdatedDate = DateTime.UtcNow;

        try
        {
            var created = await _inventoryRepository.AddInwardStockAtomicAsync(inventory, drug);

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
            _logger.LogError(ex,
                "Database error while recording inward stock for SupplierId {SupplierId}, DrugId {DrugId}, Quantity {Quantity}.",
                dto.SupplierId, dto.DrugId, dto.QuantitySupplied);
            throw;
        }
    }
}
