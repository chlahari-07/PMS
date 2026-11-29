using Common;
using Microsoft.Extensions.Logging;
using SaleReportService.DTOs;
using SaleReportService.Models;
using SaleReportService.Repositories;

namespace SaleReportService.Services;

public record ReportServiceResult<T>(ApiResponse<T> Response, int StatusCode);

public interface ISaleReportService
{
    Task<ReportServiceResult<SalesReportSummaryDto>> GetSalesReportAsync(DateTime? fromDate = null, DateTime? toDate = null);
    Task<ReportServiceResult<(byte[] FileBytes, string FileName, string ContentType)>> DownloadReportAsync(string format = "csv");
    Task<ReportServiceResult<IEnumerable<TopSellingDrugDto>>> GetTopSellingDrugsAsync(int top = 5);
    Task<ReportServiceResult<PendingPaymentsReportDto>> GetPendingPaymentsAsync();
}

public class SaleReportServiceClass : ISaleReportService
{
    private readonly ISaleReportRepository _reportRepository;
    private readonly IOrderDataClient _orderDataClient;
    private readonly IInventoryDataClient _inventoryDataClient;
    private readonly IPaymentDataClient _paymentDataClient;
    private readonly ILogger<SaleReportServiceClass> _logger;

    public SaleReportServiceClass(
        ISaleReportRepository reportRepository,
        IOrderDataClient orderDataClient,
        IInventoryDataClient inventoryDataClient,
        IPaymentDataClient paymentDataClient,
        ILogger<SaleReportServiceClass> logger)
    {
        _reportRepository = reportRepository;
        _orderDataClient = orderDataClient;
        _inventoryDataClient = inventoryDataClient;
        _paymentDataClient = paymentDataClient;
        _logger = logger;
    }

    public async Task<ReportServiceResult<SalesReportSummaryDto>> GetSalesReportAsync(DateTime? fromDate = null, DateTime? toDate = null)
    {
        if (!TryNormalizeDateRange(fromDate, toDate, out var effectiveFrom, out var effectiveTo, out var dateError))
        {
            return new ReportServiceResult<SalesReportSummaryDto>(
                ApiResponse<SalesReportSummaryDto>.FailureResult(dateError!),
                400);
        }

        var ordersResult = await _orderDataClient.GetAllOrdersAsync();
        if (!ordersResult.IsSuccess || ordersResult.Data == null)
        {
            return new ReportServiceResult<SalesReportSummaryDto>(
                ApiResponse<SalesReportSummaryDto>.FailureResult(
                    $"Unable to retrieve sales report: {ordersResult.ErrorMessage ?? "OrderService is unavailable."}"),
                503);
        }

        var completedOrders = ordersResult.Data
            .Where(o => IsPickedUpCompletedSale(o) &&
                        (!effectiveFrom.HasValue || o.OrderDate >= effectiveFrom.Value) &&
                        (!effectiveTo.HasValue || o.OrderDate <= effectiveTo.Value))
            .ToList();

        var inventoryResult = await LoadInventoryCostsIfNeededAsync(completedOrders);
        if (!inventoryResult.IsSuccess)
        {
            return new ReportServiceResult<SalesReportSummaryDto>(
                ApiResponse<SalesReportSummaryDto>.FailureResult(
                    $"Unable to retrieve purchase cost data: {inventoryResult.ErrorMessage}"),
                503);
        }

        var inventoryRecords = inventoryResult.Data ?? new List<InterServiceInventoryDto>();
        var breakdown = BuildDrugWiseSales(completedOrders, inventoryRecords);

        decimal totalRevenue = Math.Round(breakdown.TotalRevenue, 2);
        decimal totalPurchaseCost = Math.Round(breakdown.TotalPurchaseCost, 2);
        decimal totalProfit = Math.Round(totalRevenue - totalPurchaseCost, 2);
        decimal profitMargin = totalRevenue > 0 ? Math.Round((totalProfit / totalRevenue) * 100, 2) : 0m;

        DateTime? reportFromDate = fromDate ?? (completedOrders.Count > 0 ? completedOrders.Min(o => o.OrderDate).Date : null);
        DateTime? reportToDate = toDate ?? (completedOrders.Count > 0 ? completedOrders.Max(o => o.OrderDate).Date : null);

        var persistedFromDate = reportFromDate ?? DateTime.UtcNow.Date;
        var persistedToDate = reportToDate ?? persistedFromDate;
        await _reportRepository.AddAsync(new SaleReport
        {
            ReportType = DetermineReportType(persistedFromDate, persistedToDate),
            FromDate = persistedFromDate,
            ToDate = persistedToDate,
            TotalOrders = completedOrders.Count,
            TotalRevenue = totalRevenue,
            Profit = totalProfit,
            GeneratedDate = DateTime.UtcNow
        });

        var summary = new SalesReportSummaryDto
        {
            FromDate = reportFromDate,
            ToDate = reportToDate,
            TotalOrders = completedOrders.Count,
            TotalItemsSold = breakdown.TotalItemsSold,
            TotalRevenue = totalRevenue,
            TotalPurchaseCost = totalPurchaseCost,
            TotalProfit = totalProfit,
            ProfitMargin = profitMargin,
            DrugWiseSales = breakdown.DrugWiseSales,
            Warnings = breakdown.Warnings
        };

        var msg = breakdown.Warnings.Count > 0
            ? $"Sales report retrieved with warnings: {string.Join(" ", breakdown.Warnings)}"
            : "Sales report retrieved successfully.";

        return new ReportServiceResult<SalesReportSummaryDto>(
            ApiResponse<SalesReportSummaryDto>.SuccessResult(summary, msg),
            200);
    }

    public async Task<ReportServiceResult<(byte[] FileBytes, string FileName, string ContentType)>> DownloadReportAsync(string format = "csv")
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            return new ReportServiceResult<(byte[] FileBytes, string FileName, string ContentType)>(
                ApiResponse<(byte[] FileBytes, string FileName, string ContentType)>.FailureResult(
                    "Download format is required. Supported formats: csv, pdf, xls."),
                400);
        }

        var normalizedFormat = format.Trim().ToLowerInvariant();
        if (normalizedFormat != "csv" && normalizedFormat != "pdf" && normalizedFormat != "xls")
        {
            return new ReportServiceResult<(byte[] FileBytes, string FileName, string ContentType)>(
                ApiResponse<(byte[] FileBytes, string FileName, string ContentType)>.FailureResult(
                    $"Unsupported format '{format}'. Supported formats: csv, pdf, xls."),
                400);
        }

        var report = await _reportRepository.GetLatestAsync();
        if (report == null)
        {
            return new ReportServiceResult<(byte[] FileBytes, string FileName, string ContentType)>(
                ApiResponse<(byte[] FileBytes, string FileName, string ContentType)>.FailureResult(
                    "No generated sales report was found. Please generate a sales report first."),
                404);
        }

        decimal totalPurchaseCost = Math.Round(report.TotalRevenue - report.Profit, 2);
        decimal profitMargin = report.TotalRevenue > 0 ? Math.Round((report.Profit / report.TotalRevenue) * 100, 2) : 0m;

        DateTime effectiveTo = report.ToDate.TimeOfDay == TimeSpan.Zero
            ? report.ToDate.Date.AddDays(1).AddTicks(-1)
            : report.ToDate;

        var drugWiseSales = new List<DrugSalesDetailDto>();
        int totalItemsSold = 0;
        string? breakdownNote = null;

        var ordersResult = await _orderDataClient.GetAllOrdersAsync();
        if (ordersResult.IsSuccess && ordersResult.Data != null)
        {
            var matchingOrders = ordersResult.Data
                .Where(o => IsPickedUpCompletedSale(o) &&
                            o.OrderDate >= report.FromDate &&
                            o.OrderDate <= effectiveTo)
                .ToList();

            if (matchingOrders.Count > 0)
            {
                var inventoryResult = await LoadInventoryCostsIfNeededAsync(matchingOrders);
                var inventoryRecords = inventoryResult.IsSuccess && inventoryResult.Data != null
                    ? inventoryResult.Data
                    : new List<InterServiceInventoryDto>();

                var breakdown = BuildDrugWiseSales(matchingOrders, inventoryRecords);
                drugWiseSales = breakdown.DrugWiseSales;
                totalItemsSold = breakdown.TotalItemsSold;
            }
        }
        else
        {
            breakdownNote = "Item-level drug breakdown unavailable because OrderService could not be reached.";
        }

        if (normalizedFormat == "csv")
        {
            var csvBytes = ReportExportGenerator.GenerateCsv(
                report, totalItemsSold, totalPurchaseCost, profitMargin, drugWiseSales, breakdownNote);
            return new ReportServiceResult<(byte[] FileBytes, string FileName, string ContentType)>(
                ApiResponse<(byte[] FileBytes, string FileName, string ContentType)>.SuccessResult(
                    (csvBytes, $"SalesReport_{report.SaleReportId}.csv", "text/csv"),
                    "CSV sales report generated successfully."),
                200);
        }

        if (normalizedFormat == "pdf")
        {
            var pdfBytes = ReportExportGenerator.GeneratePdf(
                report, totalItemsSold, totalPurchaseCost, profitMargin, drugWiseSales, breakdownNote);
            return new ReportServiceResult<(byte[] FileBytes, string FileName, string ContentType)>(
                ApiResponse<(byte[] FileBytes, string FileName, string ContentType)>.SuccessResult(
                    (pdfBytes, $"SalesReport_{report.SaleReportId}.pdf", "application/pdf"),
                    "PDF sales report generated successfully."),
                200);
        }

        var xlsBytes = ReportExportGenerator.GenerateExcel(
            report, totalItemsSold, totalPurchaseCost, profitMargin, drugWiseSales, breakdownNote);
        return new ReportServiceResult<(byte[] FileBytes, string FileName, string ContentType)>(
            ApiResponse<(byte[] FileBytes, string FileName, string ContentType)>.SuccessResult(
                (xlsBytes, $"SalesReport_{report.SaleReportId}.xls", "application/vnd.ms-excel"),
                "Excel sales report generated successfully."),
            200);
    }

    public async Task<ReportServiceResult<IEnumerable<TopSellingDrugDto>>> GetTopSellingDrugsAsync(int top = 5)
    {
        if (top <= 0)
        {
            return new ReportServiceResult<IEnumerable<TopSellingDrugDto>>(
                ApiResponse<IEnumerable<TopSellingDrugDto>>.FailureResult("The 'top' parameter must be greater than zero."),
                400);
        }

        var ordersResult = await _orderDataClient.GetAllOrdersAsync();
        if (!ordersResult.IsSuccess || ordersResult.Data == null)
        {
            return new ReportServiceResult<IEnumerable<TopSellingDrugDto>>(
                ApiResponse<IEnumerable<TopSellingDrugDto>>.FailureResult(
                    $"Unable to retrieve top selling drugs: {ordersResult.ErrorMessage ?? "OrderService is unavailable."}"),
                503);
        }

        var completedOrders = ordersResult.Data
            .Where(IsPickedUpCompletedSale)
            .ToList();

        var inventoryResult = await LoadInventoryCostsIfNeededAsync(completedOrders);
        if (!inventoryResult.IsSuccess)
        {
            return new ReportServiceResult<IEnumerable<TopSellingDrugDto>>(
                ApiResponse<IEnumerable<TopSellingDrugDto>>.FailureResult(
                    $"Unable to retrieve purchase cost data: {inventoryResult.ErrorMessage}"),
                503);
        }

        var inventoryRecords = inventoryResult.Data ?? new List<InterServiceInventoryDto>();
        var breakdown = BuildDrugWiseSales(completedOrders, inventoryRecords);

        var ranked = breakdown.DrugWiseSales
            .OrderByDescending(d => d.QuantitySold)
            .ThenByDescending(d => d.TotalRevenue)
            .Take(top)
            .Select((item, idx) => new TopSellingDrugDto
            {
                Rank = idx + 1,
                DrugId = item.DrugId,
                DrugName = item.DrugName,
                QuantitySold = item.QuantitySold,
                TotalRevenue = item.TotalRevenue,
                TotalProfit = item.TotalProfit,
                HasMissingCostData = item.HasMissingCostData
            })
            .ToList();

        return new ReportServiceResult<IEnumerable<TopSellingDrugDto>>(
            ApiResponse<IEnumerable<TopSellingDrugDto>>.SuccessResult(ranked, "Top selling drugs aggregated from actual completed orders and purchase costs."),
            200);
    }

    public async Task<ReportServiceResult<PendingPaymentsReportDto>> GetPendingPaymentsAsync()
    {
        var ordersResult = await _orderDataClient.GetAllOrdersAsync();
        if (!ordersResult.IsSuccess || ordersResult.Data == null)
        {
            return new ReportServiceResult<PendingPaymentsReportDto>(
                ApiResponse<PendingPaymentsReportDto>.FailureResult(
                    $"Unable to retrieve pending payments: {ordersResult.ErrorMessage ?? "OrderService is unavailable."}"),
                503);
        }

        var paymentsResult = await _paymentDataClient.GetAllPaymentsAsync();
        if (!paymentsResult.IsSuccess || paymentsResult.Data == null)
        {
            return new ReportServiceResult<PendingPaymentsReportDto>(
                ApiResponse<PendingPaymentsReportDto>.FailureResult(
                    $"Unable to retrieve pending payments: {paymentsResult.ErrorMessage ?? "PaymentService is unavailable."}"),
                503);
        }

        var paymentsByOrderId = paymentsResult.Data
            .GroupBy(p => p.OrderId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(x => x.PaymentDate).ThenByDescending(x => x.PaymentId).First());

        var allOrders = ordersResult.Data
            .OrderByDescending(o => o.OrderDate)
            .ThenByDescending(o => o.OrderId)
            .ToList();

        var pendingPayments = new List<PendingPaymentItemDto>();

        foreach (var order in allOrders)
        {
            bool isOrderCancelled = string.Equals(order.OrderStatus, OrderStatuses.Cancelled, StringComparison.OrdinalIgnoreCase);
            if (isOrderCancelled)
            {
                continue;
            }

            if (paymentsByOrderId.TryGetValue(order.OrderId, out var payment))
            {
                if (string.Equals(payment.PaymentStatus, PaymentStatuses.Pending, StringComparison.OrdinalIgnoreCase))
                {
                    pendingPayments.Add(new PendingPaymentItemDto
                    {
                        OrderId = order.OrderId,
                        DoctorId = order.DoctorID,
                        OrderDate = order.OrderDate,
                        OrderAmount = order.TotalAmount,
                        PaymentStatus = PaymentStatuses.Pending,
                        PaymentMethod = payment.PaymentMethod
                    });
                }
            }
            else if (string.Equals(order.OrderStatus, OrderStatuses.Pending, StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(order.PaymentStatus, PaymentStatuses.Pending, StringComparison.OrdinalIgnoreCase))
            {
                pendingPayments.Add(new PendingPaymentItemDto
                {
                    OrderId = order.OrderId,
                    DoctorId = order.DoctorID,
                    OrderDate = order.OrderDate,
                    OrderAmount = order.TotalAmount,
                    PaymentStatus = PaymentStatuses.Pending,
                    PaymentMethod = "Not Initiated"
                });
            }
        }

        var report = new PendingPaymentsReportDto
        {
            FromDate = null,
            ToDate = null,
            TotalPendingPayments = pendingPayments.Count,
            TotalPendingAmount = Math.Round(pendingPayments.Sum(p => p.OrderAmount), 2),
            PendingPayments = pendingPayments,
            TotalFailedPayments = 0,
            TotalFailedAmount = 0m,
            FailedPayments = new List<PendingPaymentItemDto>()
        };

        return new ReportServiceResult<PendingPaymentsReportDto>(
            ApiResponse<PendingPaymentsReportDto>.SuccessResult(report, "Pending payments retrieved successfully."),
            200);
    }

    private static bool TryNormalizeDateRange(
        DateTime? fromDate,
        DateTime? toDate,
        out DateTime? effectiveFrom,
        out DateTime? effectiveTo,
        out string? error)
    {
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
        {
            effectiveFrom = null;
            effectiveTo = null;
            error = "Sales report start date must be earlier than or equal to the end date.";
            return false;
        }

        effectiveFrom = fromDate;
        effectiveTo = toDate.HasValue
            ? (toDate.Value.TimeOfDay == TimeSpan.Zero
                ? toDate.Value.Date.AddDays(1).AddTicks(-1)
                : toDate.Value)
            : null;
        error = null;
        return true;
    }

    private static bool IsPickedUpCompletedSale(InterServiceOrderDetailsDto order) =>
        string.Equals(order.OrderStatus, OrderStatuses.PickedUp, StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(order.PaymentStatus, PaymentStatuses.Pending, StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(order.PaymentStatus, PaymentStatuses.Failed, StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(order.PaymentStatus, PaymentStatuses.Cancelled, StringComparison.OrdinalIgnoreCase);

    private static (List<DrugSalesDetailDto> DrugWiseSales, int TotalItemsSold, decimal TotalRevenue, decimal TotalPurchaseCost, List<string> Warnings) BuildDrugWiseSales(
        List<InterServiceOrderDetailsDto> orders,
        List<InterServiceInventoryDto> inventoryRecords)
    {
        var missingDrugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var lineItems = orders
            .SelectMany(o => o.OrderItems.Select(oi =>
            {
                var unitCost = ResolveActualUnitCost(oi, o.OrderDate, inventoryRecords);
                if (!unitCost.HasValue)
                {
                    missingDrugs.Add($"{oi.DrugName} (ID {oi.DrugId})");
                }

                return new
                {
                    oi.DrugId,
                    oi.DrugName,
                    oi.Quantity,
                    Revenue = oi.Quantity * oi.UnitPrice,
                    Cost = unitCost.HasValue ? oi.Quantity * unitCost.Value : 0m,
                    MissingCost = !unitCost.HasValue
                };
            }))
            .ToList();

        var drugWiseSales = lineItems
            .GroupBy(x => new { x.DrugId, x.DrugName })
            .Select(g =>
            {
                int qty = g.Sum(x => x.Quantity);
                decimal rev = g.Sum(x => x.Revenue);
                decimal cost = g.Sum(x => x.Cost);
                decimal profit = rev - cost;

                return new DrugSalesDetailDto
                {
                    DrugId = g.Key.DrugId,
                    DrugName = g.Key.DrugName,
                    QuantitySold = qty,
                    SellingPrice = qty > 0 ? Math.Round(rev / qty, 2) : 0m,
                    PurchaseCostPerUnit = qty > 0 ? Math.Round(cost / qty, 2) : 0m,
                    TotalRevenue = Math.Round(rev, 2),
                    TotalPurchaseCost = Math.Round(cost, 2),
                    TotalProfit = Math.Round(profit, 2),
                    HasMissingCostData = g.Any(x => x.MissingCost)
                };
            })
            .OrderByDescending(d => d.QuantitySold)
            .ThenBy(d => d.DrugId)
            .ToList();

        var warnings = new List<string>();
        if (missingDrugs.Count > 0)
        {
            warnings.Add($"Actual purchase cost data is missing for: {string.Join(", ", missingDrugs)}. Cost was treated as $0.00 for those items.");
        }

        int totalItemsSold = lineItems.Sum(x => x.Quantity);
        decimal totalRevenue = lineItems.Sum(x => x.Revenue);
        decimal totalPurchaseCost = lineItems.Sum(x => x.Cost);

        return (drugWiseSales, totalItemsSold, totalRevenue, totalPurchaseCost, warnings);
    }

    private static string DetermineReportType(DateTime from, DateTime to)
    {
        var totalDays = (to.Date - from.Date).TotalDays + 1;
        if (totalDays <= 1) return ReportTypes.Daily;
        if (totalDays <= 7) return ReportTypes.Weekly;
        if (totalDays <= 31) return ReportTypes.Monthly;
        return ReportTypes.Yearly;
    }

    private async Task<ExternalDataResult<List<InterServiceInventoryDto>>> LoadInventoryCostsIfNeededAsync(
        List<InterServiceOrderDetailsDto> completedOrders)
    {
        bool needsInventoryLookup = completedOrders
            .SelectMany(o => o.OrderItems)
            .Any(oi => !oi.UnitCost.HasValue || oi.UnitCost.Value <= 0);

        if (!needsInventoryLookup)
        {
            return new ExternalDataResult<List<InterServiceInventoryDto>>(true, new List<InterServiceInventoryDto>(), null);
        }

        return await _inventoryDataClient.GetAllInventoryAsync();
    }

    private static decimal? ResolveActualUnitCost(
        InterServiceOrderItemDto item,
        DateTime orderDate,
        List<InterServiceInventoryDto> inventoryRecords)
    {
        if (item.UnitCost.HasValue && item.UnitCost.Value > 0)
        {
            return item.UnitCost.Value;
        }

        var matchingBatches = inventoryRecords
            .Where(i => i.DrugId == item.DrugId && i.PurchasePrice > 0)
            .ToList();

        if (matchingBatches.Count == 0)
        {
            return null;
        }

        // Prefer the latest inward purchase batch recorded on or before the order date
        var batchBeforeOrder = matchingBatches
            .Where(i => i.SupplyDate <= orderDate)
            .OrderByDescending(i => i.SupplyDate)
            .ThenByDescending(i => i.InventoryId)
            .FirstOrDefault();

        if (batchBeforeOrder != null)
        {
            return batchBeforeOrder.PurchasePrice;
        }

        // Fallback to earliest available supply batch if order predates recorded inward supply
        return matchingBatches
            .OrderBy(i => i.SupplyDate)
            .ThenBy(i => i.InventoryId)
            .First()
            .PurchasePrice;
    }
}
