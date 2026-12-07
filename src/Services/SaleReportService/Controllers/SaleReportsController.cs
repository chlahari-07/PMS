using Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaleReportService.DTOs;
using SaleReportService.Models;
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
    /// Retrieve aggregated sales report with optional date range filtering (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet]
    [ProducesResponseType(typeof(SalesReportSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetSalesReport([FromQuery] DateTime? fromDate = null, [FromQuery] DateTime? toDate = null)
    {
        var (data, statusCode, errorMessage) = await _saleReportService.GetSalesReportAsync(fromDate, toDate);
        return data != null ? Ok(data) : StatusCode(statusCode, new { message = errorMessage });
    }

    /// <summary>
    /// Download the latest generated sales report in CSV, PDF, or Excel (.xls) format (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("download")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadReport([FromQuery] string format = "csv")
    {
        var (data, statusCode, errorMessage) = await _saleReportService.DownloadReportAsync(format);
        if (!data.HasValue)
        {
            return StatusCode(statusCode, new { message = errorMessage });
        }

        var export = data.Value;
        return File(export.FileBytes, export.ContentType, export.FileName);
    }

    /// <summary>
    /// Top Selling Drugs Report: View drugs with the highest sales quantity across all historical completed orders (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("top-selling-drugs")]
    [ProducesResponseType(typeof(IEnumerable<TopSellingDrugDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetTopSellingDrugs([FromQuery] int top = 5)
    {
        var (data, statusCode, errorMessage) = await _saleReportService.GetTopSellingDrugsAsync(top);
        return data != null ? Ok(data) : StatusCode(statusCode, new { message = errorMessage });
    }

    /// <summary>
    /// Pending Payments Report: View all pending payment records without date filtering (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("/api/payments/pending")]
    [ProducesResponseType(typeof(PendingPaymentsReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetPendingPayments()
    {
        var (data, statusCode, errorMessage) = await _saleReportService.GetPendingPaymentsAsync();
        return data != null ? Ok(data) : StatusCode(statusCode, new { message = errorMessage });
    }
}
