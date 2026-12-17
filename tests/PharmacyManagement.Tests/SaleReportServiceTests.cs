using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NPOI.HSSF.UserModel;
using NUnit.Framework;
using PaymentService.Controllers;
using PaymentService.Data;
using PaymentService.Repositories;
using PaymentService.Services;
using SaleReportService.Controllers;
using SaleReportService.Data;
using SaleReportService.DTOs;
using SaleReportService.Models;
using SaleReportService.Repositories;
using SaleReportService.Security;
using SaleReportService.Services;

namespace PharmacyManagement.Tests;

[TestFixture]
public class SaleReportServiceTests
{
    private static SaleReportDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SaleReportDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new SaleReportDbContext(options);
    }

    private static SaleReportServiceClass CreateService(
        SaleReportDbContext context,
        Mock<IOrderDataClient> orderClient,
        Mock<IInventoryDataClient>? inventoryClient = null,
        Mock<IPaymentDataClient>? paymentClient = null)
    {
        inventoryClient ??= new Mock<IInventoryDataClient>();
        paymentClient ??= new Mock<IPaymentDataClient>();
        var repo = new SaleReportRepository(context);
        return new SaleReportServiceClass(
            repo,
            orderClient.Object,
            inventoryClient.Object,
            paymentClient.Object,
            NullLogger<SaleReportServiceClass>.Instance);
    }

    private static List<InterServiceOrderDetailsDto> CreateSampleOrders(DateTime baseDate) => new()
    {
        new()
        {
            OrderId = 1,
            DoctorID = 2,
            OrderDate = baseDate.AddDays(1).AddHours(10),
            TotalAmount = 120.00m,
            OrderStatus = OrderStatuses.PickedUp,
            PaymentStatus = PaymentStatuses.Successful,
            OrderItems = new List<InterServiceOrderItemDto>
            {
                new() { DrugId = 1, DrugName = "Paracetamol 500mg", Quantity = 10, UnitPrice = 12.00m, UnitCost = 8.00m }
            }
        },
        new()
        {
            OrderId = 2,
            DoctorID = 3,
            OrderDate = baseDate.AddDays(2).AddHours(15),
            TotalAmount = 150.00m,
            OrderStatus = OrderStatuses.PickedUp,
            PaymentStatus = PaymentStatuses.Successful,
            OrderItems = new List<InterServiceOrderItemDto>
            {
                new() { DrugId = 1, DrugName = "Paracetamol 500mg", Quantity = 5, UnitPrice = 12.00m, UnitCost = 8.00m },
                new() { DrugId = 2, DrugName = "Ibuprofen 400mg", Quantity = 6, UnitPrice = 15.00m, UnitCost = 10.00m }
            }
        },
        new()
        {
            OrderId = 3,
            DoctorID = 2,
            OrderDate = baseDate.AddDays(2).AddHours(16),
            TotalAmount = 500.00m,
            OrderStatus = OrderStatuses.Verified, // Paid but not PickedUp
            PaymentStatus = PaymentStatuses.Successful,
            OrderItems = new List<InterServiceOrderItemDto>
            {
                new() { DrugId = 3, DrugName = "Amoxicillin 250mg", Quantity = 25, UnitPrice = 20.00m, UnitCost = 12.00m }
            }
        },
        new()
        {
            OrderId = 4,
            DoctorID = 2,
            OrderDate = baseDate.AddDays(2).AddHours(18),
            TotalAmount = 99.00m,
            OrderStatus = OrderStatuses.Pending,
            PaymentStatus = PaymentStatuses.Pending,
            OrderItems = new List<InterServiceOrderItemDto>
            {
                new() { DrugId = 4, DrugName = "Metformin 500mg", Quantity = 3, UnitPrice = 33.00m, UnitCost = 20.00m }
            }
        },
        new()
        {
            OrderId = 5,
            DoctorID = 3,
            OrderDate = baseDate.AddDays(3).AddHours(9),
            TotalAmount = 300.00m,
            OrderStatus = OrderStatuses.Cancelled,
            PaymentStatus = PaymentStatuses.Cancelled,
            OrderItems = new List<InterServiceOrderItemDto>
            {
                new() { DrugId = 2, DrugName = "Ibuprofen 400mg", Quantity = 20, UnitPrice = 15.00m, UnitCost = 10.00m }
            }
        }
    };

    [Test]
    public async Task GetSalesReport_WithDateRange_CalculatesOnlyPickedUpOrdersAndActualCosts()
    {
        using var context = CreateDbContext();
        var baseDate = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, CreateSampleOrders(baseDate), null));

        var service = CreateService(context, orderClient);
        var result = await service.GetSalesReportAsync(baseDate, baseDate.AddDays(5));

        Assert.That(result.StatusCode, Is.EqualTo(200));
        Assert.That(result.Data, Is.Not.Null);
        var data = result.Data!;
        Assert.That(data.TotalOrders, Is.EqualTo(2));
        Assert.That(data.TotalItemsSold, Is.EqualTo(21)); // 10 + 5 + 6
        Assert.That(data.TotalRevenue, Is.EqualTo(270.00m)); // (15*12) + (6*15)
        Assert.That(data.TotalPurchaseCost, Is.EqualTo(180.00m)); // (15*8) + (6*10)
        Assert.That(data.TotalProfit, Is.EqualTo(90.00m));
        Assert.That(data.ProfitMargin, Is.EqualTo(33.33m));
        Assert.That(data.DrugWiseSales.Count, Is.EqualTo(2));

        var para = data.DrugWiseSales.Single(d => d.DrugId == 1);
        Assert.That(para.QuantitySold, Is.EqualTo(15));
        Assert.That(para.SellingPrice, Is.EqualTo(12.00m));
        Assert.That(para.PurchaseCostPerUnit, Is.EqualTo(8.00m));
        Assert.That(para.TotalRevenue, Is.EqualTo(180.00m));
        Assert.That(para.TotalPurchaseCost, Is.EqualTo(120.00m));
        Assert.That(para.TotalProfit, Is.EqualTo(60.00m));
    }

    [Test]
    public async Task GetSalesReport_WithoutDateFilters_ReturnsAllPickedUpOrders_AndPersistsReport()
    {
        using var context = CreateDbContext();
        var baseDate = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, CreateSampleOrders(baseDate), null));

        var service = CreateService(context, orderClient);
        var result = await service.GetSalesReportAsync();

        Assert.That(result.StatusCode, Is.EqualTo(200));
        Assert.That(result.Data!.TotalOrders, Is.EqualTo(2));
        Assert.That(result.Data.FromDate, Is.EqualTo(baseDate.AddDays(1).Date));
        Assert.That(result.Data.ToDate, Is.EqualTo(baseDate.AddDays(2).Date));
        Assert.That(await context.SaleReports.CountAsync(), Is.EqualTo(1));

        var saved = await context.SaleReports.SingleAsync();
        Assert.That(saved.TotalOrders, Is.EqualTo(2));
        Assert.That(saved.TotalRevenue, Is.EqualTo(270.00m));
        Assert.That(saved.Profit, Is.EqualTo(90.00m));
    }

    [Test]
    public async Task GetSalesReport_InvalidDateRange_Returns400BadRequest()
    {
        using var context = CreateDbContext();
        var orderClient = new Mock<IOrderDataClient>();
        var service = CreateService(context, orderClient);

        var result = await service.GetSalesReportAsync(
            new DateTime(2026, 11, 25, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc));

        Assert.That(result.StatusCode, Is.EqualTo(400));
        Assert.That(result.Data, Is.Null);
    }

    [Test]
    public async Task GetSalesReport_PrefersPersistedTotalCost_AndExcludesMissingCostFromProfit()
    {
        using var context = CreateDbContext();
        var orderDate = new DateTime(2026, 11, 15, 10, 0, 0, DateTimeKind.Utc);
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, new List<InterServiceOrderDetailsDto>
            {
                new()
                {
                    OrderId = 1,
                    OrderDate = orderDate,
                    OrderStatus = OrderStatuses.PickedUp,
                    PaymentStatus = PaymentStatuses.Successful,
                    TotalAmount = 1220m,
                    OrderItems = new()
                    {
                        // 120 units @ ₹5.3333... avg, exact TotalCost = 640.00 (must not round to 639.60)
                        new() { DrugId = 1, DrugName = "DrugBatch", Quantity = 120, UnitPrice = 10m, UnitCost = 5.33m, TotalCost = 640.00m },
                        // Missing historical cost must not be treated as $0.00 profit
                        new() { DrugId = 2, DrugName = "DrugMissing", Quantity = 1, UnitPrice = 20m, UnitCost = null, TotalCost = null }
                    }
                }
            }, null));

        var service = CreateService(context, orderClient);
        var result = await service.GetSalesReportAsync();

        Assert.That(result.StatusCode, Is.EqualTo(200));
        Assert.That(result.Data!.TotalRevenue, Is.EqualTo(1220.00m));
        Assert.That(result.Data.TotalPurchaseCost, Is.EqualTo(640.00m));
        Assert.That(result.Data.TotalProfit, Is.EqualTo(560.00m)); // (1200 - 640); excludes missing-cost item
        Assert.That(result.Data.Warnings, Is.Not.Empty);
        Assert.That(result.Data.DrugWiseSales.Single(d => d.DrugId == 2).HasMissingCostData, Is.True);
        Assert.That(result.Data.DrugWiseSales.Single(d => d.DrugId == 2).TotalProfit, Is.EqualTo(0m));
    }

    [Test]
    public async Task GetTopSellingDrugs_RanksDescendingByQuantitySold_AndHonorsTopCount()
    {
        using var context = CreateDbContext();
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, new List<InterServiceOrderDetailsDto>
            {
                new()
                {
                    OrderId = 1,
                    OrderDate = new DateTime(2026, 11, 10, 10, 0, 0, DateTimeKind.Utc),
                    OrderStatus = OrderStatuses.PickedUp,
                    PaymentStatus = PaymentStatuses.Successful,
                    OrderItems = new()
                    {
                        new() { DrugId = 1, DrugName = "DrugA", Quantity = 5, UnitPrice = 10m, UnitCost = 6m },
                        new() { DrugId = 2, DrugName = "DrugB", Quantity = 20, UnitPrice = 5m, UnitCost = 3m },
                        new() { DrugId = 3, DrugName = "DrugC", Quantity = 12, UnitPrice = 8m, UnitCost = 5m }
                    }
                },
                new()
                {
                    OrderId = 2,
                    OrderDate = new DateTime(2026, 11, 11, 10, 0, 0, DateTimeKind.Utc),
                    OrderStatus = OrderStatuses.Pending,
                    PaymentStatus = PaymentStatuses.Pending,
                    OrderItems = new()
                    {
                        new() { DrugId = 4, DrugName = "DrugPending", Quantity = 500, UnitPrice = 10m, UnitCost = 5m }
                    }
                }
            }, null));

        var service = CreateService(context, orderClient);
        var result = await service.GetTopSellingDrugsAsync(top: 2);

        Assert.That(result.StatusCode, Is.EqualTo(200));
        var list = result.Data!.ToList();
        Assert.That(list.Count, Is.EqualTo(2));
        Assert.That(list[0].Rank, Is.EqualTo(1));
        Assert.That(list[0].DrugId, Is.EqualTo(2));
        Assert.That(list[0].QuantitySold, Is.EqualTo(20));
        Assert.That(list[0].TotalRevenue, Is.EqualTo(100.00m));
        Assert.That(list[0].TotalProfit, Is.EqualTo(40.00m));
        Assert.That(list[1].Rank, Is.EqualTo(2));
        Assert.That(list[1].DrugId, Is.EqualTo(3));
        Assert.That(list[1].QuantitySold, Is.EqualTo(12));
    }

    [Test]
    public async Task GetTopSellingDrugs_UsesAllHistoricalPickedUpOrders_AndExcludesPendingVerifiedCancelled()
    {
        using var context = CreateDbContext();
        var baseDate = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, CreateSampleOrders(baseDate), null));

        var service = CreateService(context, orderClient);
        var result = await service.GetTopSellingDrugsAsync(top: 5);

        Assert.That(result.StatusCode, Is.EqualTo(200));
        var list = result.Data!.ToList();
        Assert.That(list.Count, Is.EqualTo(2));
        Assert.That(list[0].DrugId, Is.EqualTo(1)); // 10 + 5 = 15 across multiple days
        Assert.That(list[0].QuantitySold, Is.EqualTo(15));
        Assert.That(list[1].DrugId, Is.EqualTo(2)); // 6 from picked up order (20 from cancelled excluded)
        Assert.That(list[1].QuantitySold, Is.EqualTo(6));
    }

    [Test]
    public async Task DownloadReport_CsvAndExcelFormats_GenerateValidFilesMatchingLatestGeneratedReport()
    {
        using var context = CreateDbContext();
        var baseDate = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true,
                CreateSampleOrders(baseDate).Where(o => o.OrderStatus == OrderStatuses.PickedUp).ToList(), null));

        var service = CreateService(context, orderClient);
        // Generate report via GetSalesReportAsync -> persists latest report in DB
        var generated = await service.GetSalesReportAsync(baseDate, baseDate.AddDays(2));
        Assert.That(generated.StatusCode, Is.EqualTo(200));
        var latest = await context.SaleReports.OrderByDescending(r => r.SaleReportId).FirstAsync();

        // Default CSV download
        var csvDownload = await service.DownloadReportAsync();
        Assert.That(csvDownload.StatusCode, Is.EqualTo(200));
        Assert.That(csvDownload.Data!.Value.FileName, Is.EqualTo($"SalesReport_{latest.SaleReportId}.csv"));
        Assert.That(csvDownload.Data!.Value.ContentType, Is.EqualTo("text/csv"));
        var csvText = Encoding.UTF8.GetString(csvDownload.Data!.Value.FileBytes);
        Assert.That(csvText, Does.Contain("Paracetamol 500mg"));
        Assert.That(csvText, Does.Contain("Ibuprofen 400mg"));
        Assert.That(csvText, Does.Contain("270.00"));

        // Excel download
        var download = await service.DownloadReportAsync("xls");
        Assert.That(download.StatusCode, Is.EqualTo(200));
        var file = download.Data!.Value;
        Assert.That(file.FileName, Is.EqualTo($"SalesReport_{latest.SaleReportId}.xls"));
        Assert.That(file.ContentType, Is.EqualTo("application/vnd.ms-excel"));

        using var ms = new MemoryStream(file.FileBytes);
        using var workbook = new HSSFWorkbook(ms);
        var sheet = workbook.GetSheet("SalesReport");
        Assert.That(sheet, Is.Not.Null);
        Assert.That(sheet.GetRow(0).GetCell(0).StringCellValue, Does.Contain("Weekly Sales Report"));

        var allText = Enumerable.Range(0, sheet.LastRowNum + 1)
            .Select(r => sheet.GetRow(r))
            .Where(r => r != null)
            .SelectMany(r => r!.Cells)
            .Select(c => c.CellType == NPOI.SS.UserModel.CellType.Numeric
                ? c.NumericCellValue.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : c.StringCellValue)
            .ToList();

        Assert.That(allText, Has.Some.Contains("Paracetamol 500mg"));
        Assert.That(allText, Has.Some.Contains("Ibuprofen 400mg"));
        Assert.That(allText, Has.Some.EqualTo("270"));
        Assert.That(allText, Has.Some.EqualTo("180"));
        Assert.That(allText, Has.Some.EqualTo("90"));
    }

    [Test]
    public async Task GetPendingPayments_ReturnsAllPendingPaymentsAcrossAllDates_AndExcludesSuccessfulFailedCancelled()
    {
        using var context = CreateDbContext();
        var oldDate = new DateTime(2025, 1, 10, 10, 30, 0, DateTimeKind.Utc);
        var recentDate = new DateTime(2026, 11, 20, 10, 30, 0, DateTimeKind.Utc);
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, new List<InterServiceOrderDetailsDto>
            {
                // Order 101: Older Pending in PaymentService (UPI)
                new() { OrderId = 101, DoctorID = 2, OrderDate = oldDate, TotalAmount = 500m, OrderStatus = OrderStatuses.Pending, PaymentStatus = PaymentStatuses.Pending },
                // Order 102: Failed in PaymentService (Card) -> excluded
                new() { OrderId = 102, DoctorID = 3, OrderDate = recentDate.AddHours(1), TotalAmount = 1000m, OrderStatus = OrderStatuses.Pending, PaymentStatus = PaymentStatuses.Pending },
                // Order 103: Successful in PaymentService -> excluded
                new() { OrderId = 103, DoctorID = 4, OrderDate = recentDate.AddHours(2), TotalAmount = 750m, OrderStatus = OrderStatuses.Pending, PaymentStatus = PaymentStatuses.Pending },
                // Order 104: Recent newly checked out order with no PaymentService record yet
                new() { OrderId = 104, DoctorID = 2, OrderDate = recentDate.AddHours(3), TotalAmount = 300m, OrderStatus = OrderStatuses.Pending, PaymentStatus = PaymentStatuses.Pending },
                // Order 105: Cancelled order -> excluded
                new() { OrderId = 105, DoctorID = 5, OrderDate = recentDate.AddHours(4), TotalAmount = 200m, OrderStatus = OrderStatuses.Cancelled, PaymentStatus = PaymentStatuses.Cancelled }
            }, null));

        var paymentClient = new Mock<IPaymentDataClient>();
        paymentClient.Setup(c => c.GetAllPaymentsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServicePaymentDto>>(true, new List<InterServicePaymentDto>
            {
                new() { PaymentId = 1, OrderId = 101, Amount = 500m, PaymentStatus = PaymentStatuses.Pending, PaymentMethod = "UPI", PaymentDate = oldDate },
                new() { PaymentId = 2, OrderId = 102, Amount = 1000m, PaymentStatus = PaymentStatuses.Failed, PaymentMethod = "Card", PaymentDate = recentDate.AddHours(1) },
                new() { PaymentId = 3, OrderId = 103, Amount = 750m, PaymentStatus = PaymentStatuses.Successful, PaymentMethod = "UPI", PaymentDate = recentDate.AddHours(2) }
            }, null));

        var service = CreateService(context, orderClient, paymentClient: paymentClient);
        var result = await service.GetPendingPaymentsAsync();

        Assert.That(result.StatusCode, Is.EqualTo(200));
        var data = result.Data!;
        Assert.That(data.FromDate, Is.Null);
        Assert.That(data.ToDate, Is.Null);
        Assert.That(data.TotalPendingPayments, Is.EqualTo(2));
        Assert.That(data.TotalPendingAmount, Is.EqualTo(800.00m));
        Assert.That(data.PendingPayments.Select(p => p.OrderId), Is.EquivalentTo(new[] { 101, 104 }));
        Assert.That(data.PendingPayments.All(p => p.PaymentStatus == PaymentStatuses.Pending), Is.True);
        Assert.That(data.PendingPayments.Single(p => p.OrderId == 101).PaymentMethod, Is.EqualTo("UPI"));
        Assert.That(data.PendingPayments.Single(p => p.OrderId == 104).PaymentMethod, Is.EqualTo("Not Initiated"));

        Assert.That(data.TotalFailedPayments, Is.EqualTo(0));
        Assert.That(data.TotalFailedAmount, Is.EqualTo(0m));
        Assert.That(data.FailedPayments, Is.Empty);
    }

    [Test]
    public async Task GetPendingPayments_Returns503WhenOrderOrPaymentServiceUnavailable()
    {
        using var context = CreateDbContext();
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, new List<InterServiceOrderDetailsDto>(), null));

        var paymentClient = new Mock<IPaymentDataClient>();
        paymentClient.Setup(c => c.GetAllPaymentsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServicePaymentDto>>(false, null, "PaymentService down"));

        var service = CreateService(context, orderClient, paymentClient: paymentClient);
        var payFail = await service.GetPendingPaymentsAsync();
        Assert.That(payFail.StatusCode, Is.EqualTo(503));

        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(false, null, "OrderService down"));
        var ordFail = await service.GetPendingPaymentsAsync();
        Assert.That(ordFail.StatusCode, Is.EqualTo(503));
    }
}
