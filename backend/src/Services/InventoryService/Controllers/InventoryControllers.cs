using Common;
using InventoryService.DTOs;
using InventoryService.Models;
using InventoryService.Security;
using InventoryService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InventoryService.Controllers;

[ApiController]
[Route("api/[controller]")]
public class DrugsController : ControllerBase
{
    private readonly IDrugService _drugService;

    public DrugsController(IDrugService drugService)
    {
        _drugService = drugService;
    }

    /// <summary>
    /// View all non-expired drugs with stock strictly above minimum stock level (Available to both Admin and Doctor users)
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<DrugDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllDrugs()
    {
        var drugs = await _drugService.GetAllDrugsAsync();
        return Ok(drugs);
    }

    /// <summary>
    /// View details of a specific drug by ID (Admin and Doctor)
    /// </summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(DrugDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetDrugById(int id)
    {
        if (id <= 0) return BadRequest(new { message = "Drug ID must be greater than zero." });
        var drug = await _drugService.GetDrugByIdAsync(id);
        if (drug == null) return NotFound(new { message = $"Drug with ID {id} was not found." });
        return Ok(drug);
    }

    /// <summary>
    /// Low Stock Monitoring: View medicines whose stock is below the minimum stock level (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("low-stock")]
    [ProducesResponseType(typeof(IEnumerable<DrugDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLowStockDrugs()
    {
        var drugs = await _drugService.GetLowStockDrugsAsync();
        return Ok(drugs);
    }

    /// <summary>
    /// Expired Drug Report: View medicines that have passed their expiry date (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("expired")]
    [ProducesResponseType(typeof(IEnumerable<DrugDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetExpiredDrugs()
    {
        var drugs = await _drugService.GetExpiredDrugsAsync();
        return Ok(drugs);
    }

    /// <summary>
    /// Search drugs by name (Admin and Doctor)
    /// </summary>
    [HttpGet("search")]
    [ProducesResponseType(typeof(IEnumerable<DrugDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchDrugs([FromQuery] string? drugName)
    {
        var drugs = await _drugService.SearchDrugsAsync(drugName);
        return Ok(drugs);
    }

    /// <summary>
    /// Add a new drug (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPost]
    [ProducesResponseType(typeof(DrugDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateDrug([FromBody] CreateDrugDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(new { message = "Validation failed.", errors });
        }

        var (data, errorMessage, validationErrors) = await _drugService.CreateDrugAsync(dto);
        if (data == null)
        {
            if (errorMessage != null && errorMessage.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                return Conflict(validationErrors != null
                    ? new { message = errorMessage, errors = validationErrors }
                    : new { message = errorMessage });
            }

            return BadRequest(validationErrors != null
                ? new { message = errorMessage, errors = validationErrors }
                : new { message = errorMessage });
        }

        return CreatedAtAction(nameof(GetDrugById), new { id = data.DrugId }, data);
    }

    /// <summary>
    /// Edit an existing drug (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(DrugDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateDrug(int id, [FromBody] UpdateDrugDto dto)
    {
        if (id <= 0)
        {
            return BadRequest(new { message = "Drug ID must be greater than zero." });
        }

        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(new { message = "Validation failed.", errors });
        }

        var (data, isNotFound, errorMessage, validationErrors) = await _drugService.UpdateDrugAsync(id, dto);
        if (data == null)
        {
            if (isNotFound)
            {
                return NotFound(new { message = errorMessage });
            }

            if (errorMessage != null && errorMessage.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                return Conflict(validationErrors != null
                    ? new { message = errorMessage, errors = validationErrors }
                    : new { message = errorMessage });
            }

            return BadRequest(validationErrors != null
                ? new { message = errorMessage, errors = validationErrors }
                : new { message = errorMessage });
        }

        return Ok(data);
    }

    /// <summary>
    /// Delete a drug (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpDelete("{id:int}")]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteDrug(int id)
    {
        if (id <= 0) return BadRequest(new { message = "Drug ID must be greater than zero." });
        var deleted = await _drugService.DeleteDrugAsync(id);
        if (!deleted) return NotFound(new { message = $"Drug with ID {id} was not found." });
        return Ok(true);
    }

    /// <summary>
    /// Check stock availability for multiple drug items (Internal / OrderService / Admin)
    /// </summary>
    [InternalOrAdminAuthorize]
    [HttpPost("check-availability")]
    [ProducesResponseType(typeof(StockCheckResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CheckAvailability([FromBody] DeductStockRequestDto request)
    {
        var result = await _drugService.CheckAvailabilityAsync(request);
        return Ok(result);
    }

    /// <summary>
    /// Deduct stock for ordered items (Internal / OrderService only)
    /// </summary>
    [InternalOnlyAuthorize]
    [ApiExplorerSettings(IgnoreApi = true)]
    [HttpPost("deduct-stock")]
    [ProducesResponseType(typeof(DeductStockResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> DeductStock([FromBody] DeductStockRequestDto request)
    {
        var (data, errorMessage, errors) = await _drugService.DeductStockAsync(request);
        if (data == null)
        {
            return BadRequest(errors != null
                ? new { message = errorMessage, errors }
                : new { message = errorMessage });
        }
        return Ok(data);
    }

    /// <summary>
    /// Restore / Release stock when an order is cancelled (Internal / OrderService only)
    /// </summary>
    [InternalOnlyAuthorize]
    [ApiExplorerSettings(IgnoreApi = true)]
    [HttpPost("restore-stock")]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> RestoreStock([FromBody] DeductStockRequestDto request)
    {
        var (success, errorMessage) = await _drugService.RestoreStockAsync(request);
        if (!success) return BadRequest(new { message = errorMessage });
        return Ok(true);
    }
}

[ApiController]
[Route("api/[controller]")]
public class SuppliersController : ControllerBase
{
    private readonly ISupplierService _supplierService;

    public SuppliersController(ISupplierService supplierService)
    {
        _supplierService = supplierService;
    }

    /// <summary>
    /// View all suppliers (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<SupplierDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllSuppliers()
    {
        var suppliers = await _supplierService.GetAllSuppliersAsync();
        return Ok(suppliers);
    }

    /// <summary>
    /// View details of a specific supplier by ID (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(SupplierDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSupplierById(int id)
    {
        if (id <= 0) return BadRequest(new { message = "Supplier ID must be greater than zero." });
        var supplier = await _supplierService.GetSupplierByIdAsync(id);
        if (supplier == null) return NotFound(new { message = $"Supplier with ID {id} not found." });
        return Ok(supplier);
    }

    /// <summary>
    /// Add a new supplier (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPost]
    [ProducesResponseType(typeof(SupplierDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateSupplier([FromBody] CreateSupplierDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(new { message = "Validation failed.", errors });
        }

        var (data, errorMessage) = await _supplierService.CreateSupplierAsync(dto);
        if (data == null)
        {
            if (errorMessage != null && errorMessage.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                return Conflict(new { message = errorMessage });
            }
            return BadRequest(new { message = errorMessage });
        }
        return CreatedAtAction(nameof(GetSupplierById), new { id = data.SupplierId }, data);
    }

    /// <summary>
    /// Edit an existing supplier (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(SupplierDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateSupplier(int id, [FromBody] UpdateSupplierDto dto)
    {
        if (id <= 0)
        {
            return BadRequest(new { message = "Supplier ID must be greater than zero." });
        }

        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(new { message = "Validation failed.", errors });
        }

        var (data, isNotFound, errorMessage) = await _supplierService.UpdateSupplierAsync(id, dto);
        if (data == null)
        {
            if (isNotFound) return NotFound(new { message = errorMessage });
            if (errorMessage != null && errorMessage.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                return Conflict(new { message = errorMessage });
            }
            return BadRequest(new { message = errorMessage });
        }
        return Ok(data);
    }

    /// <summary>
    /// Delete a supplier (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpDelete("{id:int}")]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteSupplier(int id)
    {
        if (id <= 0) return BadRequest(new { message = "Supplier ID must be greater than zero." });
        var deleted = await _supplierService.DeleteSupplierAsync(id);
        if (!deleted) return NotFound(new { message = $"Supplier with ID {id} not found." });
        return Ok(true);
    }
}

[ApiController]
[Route("api/[controller]")]
public class InventoryController : ControllerBase
{
    private readonly IInventoryService _inventoryService;
    private readonly ILogger<InventoryController> _logger;

    public InventoryController(IInventoryService inventoryService, ILogger<InventoryController> logger)
    {
        _inventoryService = inventoryService;
        _logger = logger;
    }

    /// <summary>
    /// View all inventory stock records with Drug and Supplier details (Admin or trusted internal service)
    /// </summary>
    [InternalOrAdminAuthorize]
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<InventoryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetAllInventory()
    {
        try
        {
            var records = await _inventoryService.GetAllInventoryAsync();
            return Ok(records);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve inventory records.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { message = "An error occurred while retrieving inventory records." });
        }
    }

    /// <summary>
    /// View a single inventory record by ID (Admin or trusted internal service)
    /// </summary>
    [InternalOrAdminAuthorize]
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(InventoryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetInventoryById(int id)
    {
        if (id <= 0) return BadRequest(new { message = "Inventory ID must be greater than zero." });
        try
        {
            var record = await _inventoryService.GetInventoryByIdAsync(id);
            if (record == null) return NotFound(new { message = $"Inventory record with ID {id} was not found." });
            return Ok(record);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve inventory record {InventoryId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { message = "An error occurred while retrieving the inventory record." });
        }
    }

    /// <summary>
    /// Add inward stock to inventory linking Supplier and Drug with purchase price (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPost("inward")]
    [ProducesResponseType(typeof(InventoryDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> AddInventoryStock([FromBody] CreateInventoryStockDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(new { message = "Validation failed.", errors });
        }

        try
        {
            var (data, isNotFound, errorMessage) = await _inventoryService.AddInventoryStockAsync(dto);
            if (data == null)
            {
                if (isNotFound)
                {
                    return NotFound(new { message = errorMessage });
                }
                return BadRequest(new { message = errorMessage });
            }

            return CreatedAtAction(nameof(GetInventoryById), new { id = data.InventoryId }, data);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add inward inventory stock.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { message = "An error occurred while saving the inventory stock record." });
        }
    }
}
