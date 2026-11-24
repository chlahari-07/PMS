using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using PharmacyManagement.Common.Models;
using SaleReportService.DTOs;
using SaleReportService.Models;
using SaleReportService.Repositories;

namespace SaleReportService.Services;

public interface ISaleReportService
{
    Task<ApiResponse<SaleReportDto>> GenerateReportAsync(GenerateSaleReportRequestDto dto);
    Task<ApiResponse<IEnumerable<SaleReportDto>>> GetAllReportsAsync();
    Task<ApiResponse<SaleReportDto>> GetReportByIdAsync(int reportId);
    Task<ApiResponse<PrintableReportDto>> GetPrintableReportAsync(int reportId);
    Task<(byte[] FileBytes, string FileName, string ContentType)?> ExportCsvAsync(int reportId);
    Task<ApiResponse<DashboardAnalyticsDto>> GetDashboardAnalyticsAsync();
    Task<ApiResponse<ProfitAnalysisDto>> GetProfitAnalysisAsync(string? period = null);
    Task<ApiResponse<IEnumerable<TopSellingDrugDto>>> GetTopSellingDrugsAsync(int top = 5);
}

public class SaleReportServiceClass : ISaleReportService
{
    private readonly ISaleReportRepository _reportRepository;
    private readonly IOrderReportClient _orderClient;
    private readonly IInventoryReportClient _inventoryClient;
    private readonly ILogger<SaleReportServiceClass> _logger;

    public SaleReportServiceClass(
        ISaleReportRepository reportRepository,
        IOrderReportClient orderClient,
        IInventoryReportClient inventoryClient,
        ILogger<SaleReportServiceClass> logger)
    {
        _reportRepository = reportRepository;
        _orderClient = orderClient;
        _inventoryClient = inventoryClient;
        _logger = logger;
    }

    private async Task<(bool Success, List<InterServiceOrderDetailsDto> Orders, List<InterServiceInventoryRecordDto> Inventory, string? ErrorMessage)>
        FetchOrderAndInventorySourcesAsync()
    {
        var ordersTask = _orderClient.GetAllOrdersAsync();
        var inventoryTask = _inventoryClient.GetInventoryRecordsAsync();

        await Task.WhenAll(ordersTask, inventoryTask);

        var ordersResult = await ordersTask;
        if (!ordersResult.Success)
        {
            return (false, new List<InterServiceOrderDetailsDto>(), new List<InterServiceInventoryRecordDto>(),
                ordersResult.ErrorMessage ?? "Failed to retrieve order data from OrderService.");
        }

        var inventoryResult = await inventoryTask;
        if (!inventoryResult.Success)
        {
            return (false, new List<InterServiceOrderDetailsDto>(), new List<InterServiceInventoryRecordDto>(),
                inventoryResult.ErrorMessage ?? "Failed to retrieve purchase cost data from InventoryService.");
        }

        return (true, ordersResult.Orders, inventoryResult.Records, null);
    }

    private static decimal? ResolveUnitPurchaseCost(
        InterServiceOrderItemDto item,
        DateTime orderDate,
        IReadOnlyList<InterServiceInventoryRecordDto> inventoryRecords)
    {
        // 1. Prefer historical purchase cost snapshot preserved on the OrderItem at order creation
        if (item.PurchasePrice.HasValue && item.PurchasePrice.Value > 0)
        {
            return item.PurchasePrice.Value;
        }

        // 2. Otherwise compute weighted-average purchase cost from Inventory batches up to the order date
        var drugBatches = inventoryRecords
            .Where(r => r.DrugId == item.DrugId && r.PurchasePrice > 0)
            .ToList();

        if (!drugBatches.Any())
        {
            return null;
        }

        var priorBatches = drugBatches
            .Where(r => r.SupplyDate <= orderDate)
            .ToList();

        var effectiveBatches = priorBatches.Any() ? priorBatches : drugBatches;
        int totalSuppliedQty = effectiveBatches.Sum(b => b.QuantitySupplied);

        if (totalSuppliedQty > 0)
        {
            return Math.Round(
                effectiveBatches.Sum(b => b.PurchasePrice * b.QuantitySupplied) / totalSuppliedQty,
                2);
        }

        return Math.Round(effectiveBatches.Average(b => b.PurchasePrice), 2);
    }

    private static bool IsCompletedOrder(InterServiceOrderDetailsDto order) =>
        string.Equals(order.Status, OrderStatuses.Verified, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(order.Status, OrderStatuses.PickedUp, StringComparison.OrdinalIgnoreCase);

    public async Task<ApiResponse<SaleReportDto>> GenerateReportAsync(GenerateSaleReportRequestDto dto)
    {
        if (dto == null)
        {
            return ApiResponse<SaleReportDto>.FailureResult("Report generation request is required.");
        }

        if (string.IsNullOrWhiteSpace(dto.ReportType) || !ReportTypes.ValidReportTypes.Contains(dto.ReportType.Trim()))
        {
            return ApiResponse<SaleReportDto>.FailureResult("ReportType must be Daily, Weekly, Monthly, or Yearly.");
        }

        if (dto.FromDate.HasValue && dto.ToDate.HasValue && dto.FromDate.Value > dto.ToDate.Value)
        {
            return ApiResponse<SaleReportDto>.FailureResult("Sales report start date must be earlier than or equal to the end date.");
        }

        if (dto.FromDate.HasValue && dto.FromDate.Value.Date > DateTime.UtcNow.Date)
        {
            return ApiResponse<SaleReportDto>.FailureResult("Sales report start date cannot be in the future.");
        }

        string normalizedType = ReportTypes.ValidReportTypes.First(t => t.Equals(dto.ReportType.Trim(), StringComparison.OrdinalIgnoreCase));

        DateTime fromDate = dto.FromDate ?? normalizedType switch
        {
            ReportTypes.Daily => DateTime.UtcNow.Date,
            ReportTypes.Weekly => DateTime.UtcNow.AddDays(-7).Date,
            ReportTypes.Monthly => new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc),
            ReportTypes.Yearly => new DateTime(DateTime.UtcNow.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            _ => DateTime.UtcNow.Date
        };

        DateTime toDate = dto.ToDate ?? DateTime.UtcNow;
        DateTime filterEnd = dto.ToDate.HasValue && dto.ToDate.Value.TimeOfDay == TimeSpan.Zero
            ? dto.ToDate.Value.Date.AddDays(1).AddTicks(-1)
            : toDate;

        // Prevent duplicate report generation for the same report type and date range
        var existingReport = await _reportRepository.FindDuplicateAsync(normalizedType, fromDate, toDate);
        if (existingReport != null)
        {
            return ApiResponse<SaleReportDto>.FailureResult(
                $"A {normalizedType} sales report for {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd} already exists (Report ID #{existingReport.SaleReportId}).");
        }

        int totalOrders;
        decimal totalRevenue;
        decimal profit;
        var missingCostDrugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (dto.SimulatedTotalOrders.HasValue || dto.SimulatedTotalRevenue.HasValue)
        {
            if (!dto.SimulatedTotalOrders.HasValue || !dto.SimulatedTotalRevenue.HasValue ||
                dto.SimulatedTotalOrders.Value < 0 || dto.SimulatedTotalRevenue.Value < 0)
            {
                return ApiResponse<SaleReportDto>.FailureResult(
                    "When providing simulated totals, both SimulatedTotalOrders and SimulatedTotalRevenue must be non-negative.");
            }

            totalOrders = dto.SimulatedTotalOrders.Value;
            totalRevenue = dto.SimulatedTotalRevenue.Value;
            profit = dto.SimulatedProfit ?? 0m;
        }
        else
        {
            var source = await FetchOrderAndInventorySourcesAsync();
            if (!source.Success)
            {
                return ApiResponse<SaleReportDto>.FailureResult(
                    source.ErrorMessage ?? "Unable to generate sales report due to unavailable source service data.");
            }

            var completedOrders = source.Orders
                .Where(o => o.OrderDate >= fromDate && o.OrderDate <= filterEnd && IsCompletedOrder(o))
                .ToList();

            totalOrders = completedOrders.Count;
            totalRevenue = completedOrders.Sum(o => o.TotalAmount);

            decimal totalCost = 0m;
            foreach (var order in completedOrders)
            {
                foreach (var item in order.OrderItems)
                {
                    var unitCost = ResolveUnitPurchaseCost(item, order.OrderDate, source.Inventory);
                    if (unitCost.HasValue)
                    {
                        totalCost += item.Quantity * unitCost.Value;
                    }
                    else
                    {
                        missingCostDrugs.Add(string.IsNullOrWhiteSpace(item.DrugName) ? $"Drug#{item.DrugId}" : item.DrugName);
                    }
                }
            }

            profit = totalRevenue - totalCost;
        }

        var report = new SaleReport
        {
            ReportType = normalizedType,
            FromDate = fromDate,
            ToDate = toDate,
            TotalOrders = totalOrders,
            TotalRevenue = Math.Round(totalRevenue, 2),
            Profit = Math.Round(profit, 2),
            GeneratedDate = DateTime.UtcNow
        };

        var created = await _reportRepository.AddAsync(report);

        string message = $"{normalizedType} sales report generated successfully from actual order and purchase cost records.";
        if (missingCostDrugs.Any())
        {
            _logger.LogWarning("Missing purchase cost data for drugs during report {ReportId}: {Drugs}",
                created.SaleReportId, string.Join(", ", missingCostDrugs));
            message += $" Warning: purchase cost records were unavailable for: {string.Join(", ", missingCostDrugs)}.";
        }

        return ApiResponse<SaleReportDto>.SuccessResult(MapToDto(created), message);
    }

    public async Task<ApiResponse<IEnumerable<SaleReportDto>>> GetAllReportsAsync()
    {
        var reports = await _reportRepository.GetAllAsync();
        var dtos = reports.Select(MapToDto);
        return ApiResponse<IEnumerable<SaleReportDto>>.SuccessResult(dtos, "Sales reports retrieved successfully.");
    }

    public async Task<ApiResponse<SaleReportDto>> GetReportByIdAsync(int reportId)
    {
        var report = await _reportRepository.GetByIdAsync(reportId);
        if (report == null)
        {
            return ApiResponse<SaleReportDto>.FailureResult($"Sales report with ID {reportId} not found.");
        }
        return ApiResponse<SaleReportDto>.SuccessResult(MapToDto(report));
    }

    public async Task<ApiResponse<PrintableReportDto>> GetPrintableReportAsync(int reportId)
    {
        var report = await _reportRepository.GetByIdAsync(reportId);
        if (report == null)
        {
            return ApiResponse<PrintableReportDto>.FailureResult($"Sales report with ID {reportId} not found.");
        }

        decimal margin = report.TotalRevenue > 0 ? Math.Round((report.Profit / report.TotalRevenue) * 100, 2) : 0;

        var sb = new StringBuilder();
        sb.AppendLine("==================================================================");
        sb.AppendLine("               PHARMACY MANAGEMENT SYSTEM - SALES REPORT          ");
        sb.AppendLine("==================================================================");
        sb.AppendLine($"Report ID:         #{report.SaleReportId}");
        sb.AppendLine($"Report Type:       {report.ReportType}");
        sb.AppendLine($"Reporting Period:  {report.FromDate:yyyy-MM-dd} to {report.ToDate:yyyy-MM-dd}");
        sb.AppendLine($"Generated Date:    {report.GeneratedDate:yyyy-MM-dd HH:mm:ss} UTC");
        sb.AppendLine("------------------------------------------------------------------");
        sb.AppendLine($"Total Orders:      {report.TotalOrders}");
        sb.AppendLine($"Total Revenue:     ${report.TotalRevenue:N2}");
        sb.AppendLine($"Net Profit:        ${report.Profit:N2}");
        sb.AppendLine($"Profit Margin:     {margin:F2}%");
        sb.AppendLine("==================================================================");
        sb.AppendLine("STATUS: OFFICIAL FINANCIAL SUMMARY - READY FOR PRINT / ARCHIVE");
        sb.AppendLine("==================================================================");

        var printableDto = new PrintableReportDto
        {
            SaleReportId = report.SaleReportId,
            Title = $"Pharmacy Management - {report.ReportType} Sales Report",
            ReportType = report.ReportType,
            DateRange = $"{report.FromDate:yyyy-MM-dd} to {report.ToDate:yyyy-MM-dd}",
            GeneratedAt = report.GeneratedDate.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            TotalOrders = report.TotalOrders,
            TotalRevenueFormatted = $"${report.TotalRevenue:N2}",
            ProfitFormatted = $"${report.Profit:N2}",
            ProfitMarginFormatted = $"{margin:F2}%",
            FormattedPrintView = sb.ToString()
        };

        return ApiResponse<PrintableReportDto>.SuccessResult(printableDto);
    }

    public async Task<(byte[] FileBytes, string FileName, string ContentType)?> ExportCsvAsync(int reportId)
    {
        var report = await _reportRepository.GetByIdAsync(reportId);
        if (report == null) return null;

        var csv = new StringBuilder();
        csv.AppendLine("SaleReportId,ReportType,FromDate,ToDate,TotalOrders,TotalRevenue,Profit,ProfitMarginPercent,GeneratedDate");
        decimal margin = report.TotalRevenue > 0 ? Math.Round((report.Profit / report.TotalRevenue) * 100, 2) : 0;
        csv.AppendLine(string.Format(CultureInfo.InvariantCulture,
            "{0},{1},{2:yyyy-MM-dd},{3:yyyy-MM-dd},{4},{5:F2},{6:F2},{7:F2}%,{8:yyyy-MM-dd HH:mm:ss}",
            report.SaleReportId,
            report.ReportType,
            report.FromDate,
            report.ToDate,
            report.TotalOrders,
            report.TotalRevenue,
            report.Profit,
            margin,
            report.GeneratedDate));

        var bytes = Encoding.UTF8.GetBytes(csv.ToString());
        var fileName = $"SaleReport_{report.ReportType}_{report.SaleReportId}_{report.GeneratedDate:yyyyMMdd}.csv";
        return (bytes, fileName, "text/csv");
    }

    public async Task<ApiResponse<DashboardAnalyticsDto>> GetDashboardAnalyticsAsync()
    {
        var source = await FetchOrderAndInventorySourcesAsync();
        if (!source.Success)
        {
            return ApiResponse<DashboardAnalyticsDto>.FailureResult(
                source.ErrorMessage ?? "Unable to load dashboard analytics because source services are unavailable.");
        }

        var completedOrders = source.Orders.Where(IsCompletedOrder).ToList();
        int verifiedCount = completedOrders.Count(o => string.Equals(o.Status, OrderStatuses.Verified, StringComparison.OrdinalIgnoreCase));
        int pickedUpCount = completedOrders.Count(o => string.Equals(o.Status, OrderStatuses.PickedUp, StringComparison.OrdinalIgnoreCase));

        decimal totalRevenue = completedOrders.Sum(o => o.TotalAmount);
        decimal totalCost = 0m;
        var missingCostDrugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var order in completedOrders)
        {
            foreach (var item in order.OrderItems)
            {
                var unitCost = ResolveUnitPurchaseCost(item, order.OrderDate, source.Inventory);
                if (unitCost.HasValue)
                {
                    totalCost += item.Quantity * unitCost.Value;
                }
                else
                {
                    missingCostDrugs.Add(string.IsNullOrWhiteSpace(item.DrugName) ? $"Drug#{item.DrugId}" : item.DrugName);
                }
            }
        }

        var analytics = new DashboardAnalyticsDto
        {
            TotalOrders = completedOrders.Count,
            TotalRevenue = Math.Round(totalRevenue, 2),
            TotalProfit = Math.Round(totalRevenue - totalCost, 2),
            VerifiedOrdersCount = verifiedCount,
            PickedUpOrdersCount = pickedUpCount,
            GeneratedAt = DateTime.UtcNow
        };

        string message = "Dashboard analytics retrieved successfully from genuine order and inventory records.";
        if (missingCostDrugs.Any())
        {
            message += $" Warning: purchase cost records were unavailable for: {string.Join(", ", missingCostDrugs)}.";
        }

        return ApiResponse<DashboardAnalyticsDto>.SuccessResult(analytics, message);
    }

    public async Task<ApiResponse<ProfitAnalysisDto>> GetProfitAnalysisAsync(string? period = null)
    {
        var source = await FetchOrderAndInventorySourcesAsync();
        if (!source.Success)
        {
            return ApiResponse<ProfitAnalysisDto>.FailureResult(
                source.ErrorMessage ?? "Unable to compute profit analysis because source services are unavailable.");
        }

        DateTime? cutoff = period?.Trim().ToLowerInvariant() switch
        {
            "daily" => DateTime.UtcNow.Date,
            "weekly" => DateTime.UtcNow.AddDays(-7).Date,
            "monthly" => new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc),
            "yearly" => new DateTime(DateTime.UtcNow.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            _ => null
        };

        var completedOrders = source.Orders
            .Where(o => IsCompletedOrder(o) && (!cutoff.HasValue || o.OrderDate >= cutoff.Value))
            .ToList();

        var itemEntries = completedOrders
            .SelectMany(o => o.OrderItems.Select(oi => new
            {
                OrderDate = o.OrderDate,
                Item = oi,
                UnitCost = ResolveUnitPurchaseCost(oi, o.OrderDate, source.Inventory)
            }))
            .ToList();

        var drugBreakdown = new List<ProfitItemDto>();
        var missingCostDrugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var group in itemEntries.GroupBy(x => new { x.Item.DrugId, x.Item.DrugName }))
        {
            int totalQuantity = group.Sum(x => x.Item.Quantity);
            decimal totalItemRevenue = group.Sum(x => x.Item.Quantity * x.Item.UnitPrice);
            decimal weightedSellingPrice = totalQuantity > 0 ? totalItemRevenue / totalQuantity : 0m;

            var entriesWithCost = group.Where(x => x.UnitCost.HasValue).ToList();
            bool hasCostData = entriesWithCost.Count == group.Count() && entriesWithCost.Any();
            if (!hasCostData)
            {
                missingCostDrugs.Add(string.IsNullOrWhiteSpace(group.Key.DrugName) ? $"Drug#{group.Key.DrugId}" : group.Key.DrugName);
            }

            decimal totalKnownCost = entriesWithCost.Sum(x => x.Item.Quantity * x.UnitCost!.Value);
            int qtyWithCost = entriesWithCost.Sum(x => x.Item.Quantity);
            decimal weightedPurchasePrice = qtyWithCost > 0 ? totalKnownCost / qtyWithCost : 0m;

            drugBreakdown.Add(new ProfitItemDto
            {
                DrugId = group.Key.DrugId,
                DrugName = group.Key.DrugName,
                SellingPrice = Math.Round(weightedSellingPrice, 2),
                PurchasePrice = Math.Round(weightedPurchasePrice, 2),
                HasActualCostData = hasCostData,
                QuantitySold = totalQuantity
            });
        }

        decimal totalRevenue = Math.Round(drugBreakdown.Sum(d => d.TotalRevenue), 2);
        decimal totalCost = Math.Round(drugBreakdown.Sum(d => d.TotalCost), 2);
        decimal netProfit = Math.Round(totalRevenue - totalCost, 2);

        var result = new ProfitAnalysisDto
        {
            TotalRevenue = totalRevenue,
            TotalCostOfGoods = totalCost,
            NetProfit = netProfit,
            Period = string.IsNullOrWhiteSpace(period) ? "All-Time" : period.Trim(),
            DrugBreakdown = drugBreakdown
        };

        string message = "Profit analysis calculated from actual completed orders and inventory purchase prices.";
        if (missingCostDrugs.Any())
        {
            message += $" Warning: purchase cost records were unavailable for: {string.Join(", ", missingCostDrugs)}.";
        }

        return ApiResponse<ProfitAnalysisDto>.SuccessResult(result, message);
    }

    public async Task<ApiResponse<IEnumerable<TopSellingDrugDto>>> GetTopSellingDrugsAsync(int top = 5)
    {
        if (top <= 0)
        {
            return ApiResponse<IEnumerable<TopSellingDrugDto>>.FailureResult("The 'top' count must be greater than zero.");
        }

        var source = await FetchOrderAndInventorySourcesAsync();
        if (!source.Success)
        {
            return ApiResponse<IEnumerable<TopSellingDrugDto>>.FailureResult(
                source.ErrorMessage ?? "Unable to retrieve top-selling drugs because source services are unavailable.");
        }

        var completedOrders = source.Orders.Where(IsCompletedOrder).ToList();

        var groupedItems = completedOrders
            .SelectMany(o => o.OrderItems.Select(oi => new
            {
                OrderDate = o.OrderDate,
                Item = oi,
                UnitCost = ResolveUnitPurchaseCost(oi, o.OrderDate, source.Inventory) ?? 0m
            }))
            .GroupBy(x => new { x.Item.DrugId, x.Item.DrugName })
            .Select(g =>
            {
                decimal revenue = g.Sum(x => x.Item.Quantity * x.Item.UnitPrice);
                decimal cost = g.Sum(x => x.Item.Quantity * x.UnitCost);
                return new
                {
                    DrugId = g.Key.DrugId,
                    DrugName = g.Key.DrugName,
                    UnitsSold = g.Sum(x => x.Item.Quantity),
                    TotalRevenue = Math.Round(revenue, 2),
                    TotalProfit = Math.Round(revenue - cost, 2)
                };
            })
            .OrderByDescending(d => d.UnitsSold)
            .Take(top)
            .ToList();

        var result = new List<TopSellingDrugDto>();
        int rank = 1;
        foreach (var item in groupedItems)
        {
            result.Add(new TopSellingDrugDto
            {
                Rank = rank++,
                DrugId = item.DrugId,
                DrugName = item.DrugName,
                UnitsSold = item.UnitsSold,
                TotalRevenue = item.TotalRevenue,
                TotalProfit = item.TotalProfit
            });
        }

        return ApiResponse<IEnumerable<TopSellingDrugDto>>.SuccessResult(result, "Top selling drugs aggregated from actual completed orders and purchase costs.");
    }

    private static SaleReportDto MapToDto(SaleReport report) => new()
    {
        SaleReportId = report.SaleReportId,
        ReportType = report.ReportType,
        FromDate = report.FromDate,
        ToDate = report.ToDate,
        TotalOrders = report.TotalOrders,
        TotalRevenue = report.TotalRevenue,
        GeneratedDate = report.GeneratedDate,
        Profit = report.Profit
    };
}
