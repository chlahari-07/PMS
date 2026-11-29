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
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<DrugDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllDrugs()
    {
        var result = await _drugService.GetAllDrugsAsync();
        return Ok(result);
    }

    /// <summary>
    /// View details of a specific drug by ID (Admin and Doctor)
    /// </summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<DrugDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetDrugById(int id)
    {
        var result = await _drugService.GetDrugByIdAsync(id);
        if (!result.Success) return NotFound(result);
        return Ok(result);
    }

    /// <summary>
    /// Low Stock Monitoring: View medicines whose stock is below the minimum stock level (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("low-stock")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<DrugDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLowStockDrugs()
    {
        var result = await _drugService.GetLowStockDrugsAsync();
        return Ok(result);
    }

    /// <summary>
    /// Expired Drug Report: View medicines that have passed their expiry date (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("expired")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<DrugDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetExpiredDrugs()
    {
        var result = await _drugService.GetExpiredDrugsAsync();
        return Ok(result);
    }

    /// <summary>
    /// Search drugs by name (Admin and Doctor)
    /// </summary>
    [HttpGet("search")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<DrugDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchDrugs([FromQuery] string? drugName)
    {
        var result = await _drugService.SearchDrugsAsync(drugName);
        return Ok(result);
    }

    /// <summary>
    /// Add a new drug (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<DrugDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateDrug([FromBody] CreateDrugDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(ApiResponse<DrugDto>.FailureResult("Validation failed.", errors));
        }

        var result = await _drugService.CreateDrugAsync(dto);
        if (!result.Success) return BadRequest(result);
        return CreatedAtAction(nameof(GetDrugById), new { id = result.Data!.DrugId }, result);
    }

    /// <summary>
    /// Edit an existing drug (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<DrugDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateDrug(int id, [FromBody] UpdateDrugDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(ApiResponse<DrugDto>.FailureResult("Validation failed.", errors));
        }

        var result = await _drugService.UpdateDrugAsync(id, dto);
        if (!result.Success)
        {
            return result.Message.Contains("not found", StringComparison.OrdinalIgnoreCase)
                ? NotFound(result)
                : BadRequest(result);
        }
        return Ok(result);
    }

    /// <summary>
    /// Delete a drug (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpDelete("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteDrug(int id)
    {
        var result = await _drugService.DeleteDrugAsync(id);
        if (!result.Success) return NotFound(result);
        return Ok(result);
    }

    /// <summary>
    /// Check stock availability for multiple drug items (Internal / OrderService / Admin)
    /// </summary>
    [InternalOrAdminAuthorize]
    [HttpPost("check-availability")]
    [ProducesResponseType(typeof(ApiResponse<StockCheckResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CheckAvailability([FromBody] DeductStockRequestDto request)
    {
        var result = await _drugService.CheckAvailabilityAsync(request);
        return Ok(result);
    }

    /// <summary>
    /// Deduct stock for ordered items (Internal / OrderService / Admin)
    /// </summary>
    [InternalOrAdminAuthorize]
    [HttpPost("deduct-stock")]
    [ProducesResponseType(typeof(ApiResponse<DeductStockResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> DeductStock([FromBody] DeductStockRequestDto request)
    {
        var result = await _drugService.DeductStockAsync(request);
        if (!result.Success) return BadRequest(result);
        return Ok(result);
    }

    /// <summary>
    /// Restore / Release stock when an order is cancelled (Internal / OrderService / Admin)
    /// </summary>
    [InternalOrAdminAuthorize]
    [HttpPost("restore-stock")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> RestoreStock([FromBody] DeductStockRequestDto request)
    {
        var result = await _drugService.RestoreStockAsync(request);
        if (!result.Success) return BadRequest(result);
        return Ok(result);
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
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<SupplierDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllSuppliers()
    {
        var result = await _supplierService.GetAllSuppliersAsync();
        return Ok(result);
    }

    /// <summary>
    /// View details of a specific supplier by ID (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<SupplierDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSupplierById(int id)
    {
        var result = await _supplierService.GetSupplierByIdAsync(id);
        if (!result.Success) return NotFound(result);
        return Ok(result);
    }

    /// <summary>
    /// Add a new supplier (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<SupplierDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateSupplier([FromBody] CreateSupplierDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(ApiResponse<SupplierDto>.FailureResult("Validation failed.", errors));
        }

        var result = await _supplierService.CreateSupplierAsync(dto);
        if (!result.Success) return BadRequest(result);
        return CreatedAtAction(nameof(GetSupplierById), new { id = result.Data!.SupplierId }, result);
    }

    /// <summary>
    /// Edit an existing supplier (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<SupplierDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateSupplier(int id, [FromBody] UpdateSupplierDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(ApiResponse<SupplierDto>.FailureResult("Validation failed.", errors));
        }

        var result = await _supplierService.UpdateSupplierAsync(id, dto);
        if (!result.Success) return NotFound(result);
        return Ok(result);
    }

    /// <summary>
    /// Delete a supplier (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpDelete("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteSupplier(int id)
    {
        var result = await _supplierService.DeleteSupplierAsync(id);
        if (!result.Success) return NotFound(result);
        return Ok(result);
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
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<InventoryDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetAllInventory()
    {
        try
        {
            var result = await _inventoryService.GetAllInventoryAsync();
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve inventory records.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                ApiResponse<IEnumerable<InventoryDto>>.FailureResult("An error occurred while retrieving inventory records."));
        }
    }

    /// <summary>
    /// View a single inventory record by ID (Admin or trusted internal service)
    /// </summary>
    [InternalOrAdminAuthorize]
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<InventoryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetInventoryById(int id)
    {
        try
        {
            var result = await _inventoryService.GetInventoryByIdAsync(id);
            if (!result.Success) return NotFound(result);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve inventory record {InventoryId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError,
                ApiResponse<InventoryDto>.FailureResult("An error occurred while retrieving the inventory record."));
        }
    }

    /// <summary>
    /// Add inward stock to inventory linking Supplier and Drug with purchase price (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPost("inward")]
    [ProducesResponseType(typeof(ApiResponse<InventoryDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<InventoryDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<InventoryDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> AddInventoryStock([FromBody] CreateInventoryStockDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(ApiResponse<InventoryDto>.FailureResult("Validation failed.", errors));
        }

        try
        {
            var result = await _inventoryService.AddInventoryStockAsync(dto);
            if (!result.Success)
            {
                if (result.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
                {
                    return NotFound(result);
                }
                return BadRequest(result);
            }

            return CreatedAtAction(nameof(GetInventoryById), new { id = result.Data!.InventoryId }, result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add inward inventory stock.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                ApiResponse<InventoryDto>.FailureResult("An error occurred while saving the inventory stock record."));
        }
    }
}
