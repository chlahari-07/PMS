using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PharmacyManagement.Common.Models;
using SaleReportService.DTOs;
using SaleReportService.Services;

namespace SaleReportService.Controllers;

[ApiController]
[Route("api/[controller]")]
public class SaleReportsController : ControllerBase
{
    private readonly ISaleReportService _saleReportService;

    public SaleReportsController(ISaleReportService saleReportService)
    {
        _saleReportService = saleReportService;
    }

    /// <summary>
    /// View all generated sales reports (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<SaleReportDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllReports()
    {
        var result = await _saleReportService.GetAllReportsAsync();
        return Ok(result);
    }

    /// <summary>
    /// View sales report details by ID (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<SaleReportDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetReportById(int id)
    {
        var result = await _saleReportService.GetReportByIdAsync(id);
        if (!result.Success) return NotFound(result);
        return Ok(result);
    }

    /// <summary>
    /// Generate a new sales report: Daily, Weekly, Monthly, or Yearly (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPost("generate")]
    [ProducesResponseType(typeof(ApiResponse<SaleReportDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GenerateReport([FromBody] GenerateSaleReportRequestDto dto)
    {
        if (dto == null || !ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(ApiResponse<SaleReportDto>.FailureResult("Validation error", errors));
        }

        var result = await _saleReportService.GenerateReportAsync(dto);
        if (!result.Success)
        {
            if (result.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                return Conflict(result);
            }

            if (result.Message.Contains("unavailable", StringComparison.OrdinalIgnoreCase) ||
                result.Message.Contains("returned HTTP", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, result);
            }

            return BadRequest(result);
        }
        return CreatedAtAction(nameof(GetReportById), new { id = result.Data!.SaleReportId }, result);
    }

    /// <summary>
    /// Download sales report as a CSV file (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("{id:int}/download")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadReport(int id)
    {
        var export = await _saleReportService.ExportCsvAsync(id);
        if (export == null)
        {
            return NotFound(ApiResponse<string>.FailureResult($"Sale report ID {id} not found."));
        }

        return File(export.Value.FileBytes, export.Value.ContentType, export.Value.FileName);
    }

    /// <summary>
    /// Print sales report - retrieves formatted printable report layout (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("{id:int}/print")]
    [ProducesResponseType(typeof(ApiResponse<PrintableReportDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> PrintReport(int id)
    {
        var result = await _saleReportService.GetPrintableReportAsync(id);
        if (!result.Success) return NotFound(result);
        return Ok(result);
    }

    /// <summary>
    /// Dashboard Analytics: View overall statistics such as total orders, revenue, and profit (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("analytics/dashboard")]
    [ProducesResponseType(typeof(ApiResponse<DashboardAnalyticsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetDashboardAnalytics()
    {
        var result = await _saleReportService.GetDashboardAnalyticsAsync();
        if (!result.Success)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, result);
        }
        return Ok(result);
    }

    /// <summary>
    /// Profit Analysis: View profit generated based on purchase price and selling price (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("analytics/profit")]
    [ProducesResponseType(typeof(ApiResponse<ProfitAnalysisDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetProfitAnalysis([FromQuery] string? period = null)
    {
        var result = await _saleReportService.GetProfitAnalysisAsync(period);
        if (!result.Success)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, result);
        }
        return Ok(result);
    }

    /// <summary>
    /// Top Selling Drugs Report: View drugs with the highest sales quantity (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("analytics/top-selling")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<TopSellingDrugDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetTopSellingDrugs([FromQuery] int top = 5)
    {
        var result = await _saleReportService.GetTopSellingDrugsAsync(top);
        if (!result.Success)
        {
            return result.Message.Contains("greater than zero", StringComparison.OrdinalIgnoreCase)
                ? BadRequest(result)
                : StatusCode(StatusCodes.Status503ServiceUnavailable, result);
        }
        return Ok(result);
    }
}
