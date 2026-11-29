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
        Assert.That(result.Response.Success, Is.True);
        var data = result.Response.Data!;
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
        Assert.That(result.Response.Data!.TotalOrders, Is.EqualTo(2));
        Assert.That(result.Response.Data.FromDate, Is.EqualTo(baseDate.AddDays(1).Date));
        Assert.That(result.Response.Data.ToDate, Is.EqualTo(baseDate.AddDays(2).Date));
        Assert.That(await context.SaleReports.CountAsync(), Is.EqualTo(1));

        var saved = await context.SaleReports.SingleAsync();
        Assert.That(saved.TotalOrders, Is.EqualTo(2));
        Assert.That(saved.TotalRevenue, Is.EqualTo(270.00m));
        Assert.That(saved.Profit, Is.EqualTo(90.00m));
    }

    [Test]
    public async Task GetSalesReport_ToDateAtMidnight_IncludesAfternoonOrdersOnSameDay()
    {
        using var context = CreateDbContext();
        var baseDate = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, CreateSampleOrders(baseDate), null));

        var service = CreateService(context, orderClient);
        var targetDay = baseDate.AddDays(2); // Order 2 is at 15:00
        var result = await service.GetSalesReportAsync(targetDay, targetDay);

        Assert.That(result.StatusCode, Is.EqualTo(200));
        Assert.That(result.Response.Data!.TotalOrders, Is.EqualTo(1));
        Assert.That(result.Response.Data.TotalRevenue, Is.EqualTo(150.00m));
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
        Assert.That(result.Response.Success, Is.False);
    }

    [Test]
    public async Task GetSalesReport_EmptyOrders_HandlesZeroRevenueWithoutDivisionByZero()
    {
        using var context = CreateDbContext();
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, new List<InterServiceOrderDetailsDto>(), null));

        var service = CreateService(context, orderClient);
        var result = await service.GetSalesReportAsync(
            new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 11, 25, 0, 0, 0, DateTimeKind.Utc));

        Assert.That(result.StatusCode, Is.EqualTo(200));
        Assert.That(result.Response.Data!.TotalOrders, Is.EqualTo(0));
        Assert.That(result.Response.Data.TotalItemsSold, Is.EqualTo(0));
        Assert.That(result.Response.Data.TotalRevenue, Is.EqualTo(0m));
        Assert.That(result.Response.Data.TotalPurchaseCost, Is.EqualTo(0m));
        Assert.That(result.Response.Data.TotalProfit, Is.EqualTo(0m));
        Assert.That(result.Response.Data.ProfitMargin, Is.EqualTo(0m));
        Assert.That(result.Response.Data.DrugWiseSales, Is.Empty);
    }

    [Test]
    public async Task GetSalesReport_ExcludesPickedUpOrdersWithPendingOrFailedPaymentStatus()
    {
        using var context = CreateDbContext();
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, new List<InterServiceOrderDetailsDto>
            {
                new()
                {
                    OrderId = 10,
                    OrderDate = DateTime.UtcNow,
                    OrderStatus = OrderStatuses.PickedUp,
                    PaymentStatus = PaymentStatuses.Pending,
                    TotalAmount = 100m,
                    OrderItems = new() { new() { DrugId = 1, DrugName = "DrugA", Quantity = 2, UnitPrice = 50m, UnitCost = 30m } }
                },
                new()
                {
                    OrderId = 11,
                    OrderDate = DateTime.UtcNow,
                    OrderStatus = OrderStatuses.PickedUp,
                    PaymentStatus = PaymentStatuses.Failed,
                    TotalAmount = 100m,
                    OrderItems = new() { new() { DrugId = 1, DrugName = "DrugA", Quantity = 2, UnitPrice = 50m, UnitCost = 30m } }
                }
            }, null));

        var service = CreateService(context, orderClient);
        var result = await service.GetSalesReportAsync();

        Assert.That(result.StatusCode, Is.EqualTo(200));
        Assert.That(result.Response.Data!.TotalOrders, Is.EqualTo(0));
        Assert.That(result.Response.Data.TotalRevenue, Is.EqualTo(0m));
    }

    [Test]
    public async Task GetSalesReport_ResolvesHistoricalInventoryCost_AndWarnsWhenMissing()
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
                    TotalAmount = 60m,
                    OrderItems = new()
                    {
                        new() { DrugId = 1, DrugName = "DrugBatch", Quantity = 2, UnitPrice = 20m, UnitCost = null },
                        new() { DrugId = 2, DrugName = "DrugMissing", Quantity = 1, UnitPrice = 20m, UnitCost = null }
                    }
                }
            }, null));

        var inventoryClient = new Mock<IInventoryDataClient>();
        inventoryClient.Setup(c => c.GetAllInventoryAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceInventoryDto>>(true, new List<InterServiceInventoryDto>
            {
                new() { InventoryId = 1, DrugId = 1, PurchasePrice = 7.00m, SupplyDate = orderDate.AddDays(-10) },
                new() { InventoryId = 2, DrugId = 1, PurchasePrice = 11.00m, SupplyDate = orderDate.AddDays(-2) },
                new() { InventoryId = 3, DrugId = 1, PurchasePrice = 15.00m, SupplyDate = orderDate.AddDays(5) }
            }, null));

        var service = CreateService(context, orderClient, inventoryClient);
        var result = await service.GetSalesReportAsync();

        Assert.That(result.StatusCode, Is.EqualTo(200));
        Assert.That(result.Response.Data!.TotalRevenue, Is.EqualTo(60.00m));
        Assert.That(result.Response.Data.TotalPurchaseCost, Is.EqualTo(22.00m)); // 2 * 11.00
        Assert.That(result.Response.Data.TotalProfit, Is.EqualTo(38.00m));
        Assert.That(result.Response.Data.Warnings, Is.Not.Empty);
        Assert.That(result.Response.Data.DrugWiseSales.Single(d => d.DrugId == 2).HasMissingCostData, Is.True);
    }

    [Test]
    public async Task GetSalesReport_WhenOrderOrInventoryServiceFails_Returns503()
    {
        using var context = CreateDbContext();
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(false, null, "OrderService down"));

        var service = CreateService(context, orderClient);
        var fail1 = await service.GetSalesReportAsync();
        Assert.That(fail1.StatusCode, Is.EqualTo(503));

        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, new List<InterServiceOrderDetailsDto>
            {
                new()
                {
                    OrderId = 1,
                    OrderDate = DateTime.UtcNow,
                    OrderStatus = OrderStatuses.PickedUp,
                    PaymentStatus = PaymentStatuses.Successful,
                    OrderItems = new() { new() { DrugId = 1, DrugName = "D", Quantity = 1, UnitPrice = 10m, UnitCost = null } }
                }
            }, null));

        var inventoryClient = new Mock<IInventoryDataClient>();
        inventoryClient.Setup(c => c.GetAllInventoryAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceInventoryDto>>(false, null, "Inventory down"));

        var service2 = CreateService(context, orderClient, inventoryClient);
        var fail2 = await service2.GetSalesReportAsync();
        Assert.That(fail2.StatusCode, Is.EqualTo(503));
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
        var list = result.Response.Data!.ToList();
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
        var list = result.Response.Data!.ToList();
        Assert.That(list.Count, Is.EqualTo(2));
        Assert.That(list[0].DrugId, Is.EqualTo(1)); // 10 + 5 = 15 across multiple days
        Assert.That(list[0].QuantitySold, Is.EqualTo(15));
        Assert.That(list[1].DrugId, Is.EqualTo(2)); // 6 from picked up order (20 from cancelled excluded)
        Assert.That(list[1].QuantitySold, Is.EqualTo(6));
    }

    [Test]
    public async Task GetTopSellingDrugs_InvalidTop_Returns400BadRequest()
    {
        using var context = CreateDbContext();
        var service = CreateService(context, new Mock<IOrderDataClient>());

        var zeroTop = await service.GetTopSellingDrugsAsync(0);
        Assert.That(zeroTop.StatusCode, Is.EqualTo(400));

        var negTop = await service.GetTopSellingDrugsAsync(-3);
        Assert.That(negTop.StatusCode, Is.EqualTo(400));
    }

    [Test]
    public async Task DownloadReport_PdfFormat_GeneratesValidPdfFromLatestSavedReport()
    {
        using var context = CreateDbContext();
        var baseDate = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var older = new SaleReport
        {
            ReportType = ReportTypes.Daily,
            FromDate = baseDate,
            ToDate = baseDate,
            TotalOrders = 1,
            TotalRevenue = 50.00m,
            Profit = 10.00m,
            GeneratedDate = DateTime.UtcNow.AddDays(-1)
        };
        var latest = new SaleReport
        {
            ReportType = ReportTypes.Monthly,
            FromDate = baseDate,
            ToDate = baseDate.AddDays(5),
            TotalOrders = 2,
            TotalRevenue = 270.00m,
            Profit = 90.00m,
            GeneratedDate = DateTime.UtcNow
        };
        context.SaleReports.AddRange(older, latest);
        await context.SaveChangesAsync();

        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, CreateSampleOrders(baseDate), null));

        var service = CreateService(context, orderClient);
        var download = await service.DownloadReportAsync("pdf");

        Assert.That(download.StatusCode, Is.EqualTo(200));
        Assert.That(download.Response.Success, Is.True);
        var file = download.Response.Data;
        Assert.That(file.FileName, Is.EqualTo($"SalesReport_{latest.SaleReportId}.pdf"));
        Assert.That(file.ContentType, Is.EqualTo("application/pdf"));
        Assert.That(file.FileBytes.Length, Is.GreaterThan(500));
        Assert.That(Encoding.ASCII.GetString(file.FileBytes, 0, 5), Is.EqualTo("%PDF-"));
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
        Assert.That(csvDownload.Response.Data.FileName, Is.EqualTo($"SalesReport_{latest.SaleReportId}.csv"));
        Assert.That(csvDownload.Response.Data.ContentType, Is.EqualTo("text/csv"));
        var csvText = Encoding.UTF8.GetString(csvDownload.Response.Data.FileBytes);
        Assert.That(csvText, Does.Contain("Paracetamol 500mg"));
        Assert.That(csvText, Does.Contain("Ibuprofen 400mg"));
        Assert.That(csvText, Does.Contain("270.00"));

        // Excel download
        var download = await service.DownloadReportAsync("xls");
        Assert.That(download.StatusCode, Is.EqualTo(200));
        var file = download.Response.Data;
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
    public async Task DownloadReport_CaseInsensitiveFormat_WorksForCsvPdfAndXls()
    {
        using var context = CreateDbContext();
        var saved = new SaleReport
        {
            ReportType = ReportTypes.Daily,
            FromDate = DateTime.UtcNow.Date,
            ToDate = DateTime.UtcNow.Date,
            TotalOrders = 1,
            TotalRevenue = 100m,
            Profit = 35m
        };
        context.SaleReports.Add(saved);
        await context.SaveChangesAsync();

        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, new List<InterServiceOrderDetailsDto>(), null));

        var service = CreateService(context, orderClient);
        var csvMixed = await service.DownloadReportAsync("CsV");
        var pdfUpper = await service.DownloadReportAsync("PDF");
        var xlsMixed = await service.DownloadReportAsync("Xls");

        Assert.That(csvMixed.StatusCode, Is.EqualTo(200));
        Assert.That(csvMixed.Response.Data.FileName, Is.EqualTo($"SalesReport_{saved.SaleReportId}.csv"));
        Assert.That(pdfUpper.StatusCode, Is.EqualTo(200));
        Assert.That(pdfUpper.Response.Data.FileName, Is.EqualTo($"SalesReport_{saved.SaleReportId}.pdf"));
        Assert.That(xlsMixed.StatusCode, Is.EqualTo(200));
        Assert.That(xlsMixed.Response.Data.FileName, Is.EqualTo($"SalesReport_{saved.SaleReportId}.xls"));
    }

    [Test]
    public async Task DownloadReport_UnsupportedFormat_Returns400_AndNoReportInDb_Returns404()
    {
        using var context = CreateDbContext();
        var service = CreateService(context, new Mock<IOrderDataClient>());

        var notFoundCsv = await service.DownloadReportAsync("csv");
        Assert.That(notFoundCsv.StatusCode, Is.EqualTo(404));

        var notFoundPdf = await service.DownloadReportAsync("pdf");
        Assert.That(notFoundPdf.StatusCode, Is.EqualTo(404));

        var badFormat = await service.DownloadReportAsync("xml");
        Assert.That(badFormat.StatusCode, Is.EqualTo(400));

        var emptyFormat = await service.DownloadReportAsync("");
        Assert.That(emptyFormat.StatusCode, Is.EqualTo(400));
    }

    [Test]
    public async Task DownloadReport_WhenOrderServiceUnavailable_StillGeneratesFileFromSavedReport()
    {
        using var context = CreateDbContext();
        var saved = new SaleReport
        {
            ReportType = ReportTypes.Monthly,
            FromDate = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc),
            ToDate = new DateTime(2026, 10, 31, 0, 0, 0, DateTimeKind.Utc),
            TotalOrders = 142,
            TotalRevenue = 28450.00m,
            Profit = 9957.50m,
            GeneratedDate = DateTime.UtcNow
        };
        context.SaleReports.Add(saved);
        await context.SaveChangesAsync();

        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(false, null, "Unavailable"));

        var service = CreateService(context, orderClient);
        var csv = await service.DownloadReportAsync("csv");
        var pdf = await service.DownloadReportAsync("pdf");
        var xls = await service.DownloadReportAsync("xls");

        Assert.That(csv.StatusCode, Is.EqualTo(200));
        Assert.That(pdf.StatusCode, Is.EqualTo(200));
        Assert.That(xls.StatusCode, Is.EqualTo(200));
        Assert.That(Encoding.ASCII.GetString(pdf.Response.Data.FileBytes, 0, 5), Is.EqualTo("%PDF-"));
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
        var data = result.Response.Data!;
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

    [Test]
    public void SaleReportsController_OnlyExposesFourRemainingActions_AndRequiresAdminRole()
    {
        var controllerType = typeof(SaleReportsController);
        var publicMethods = controllerType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        var methodNames = publicMethods.Select(m => m.Name).ToList();
        Assert.That(methodNames, Is.EquivalentTo(new[]
        {
            nameof(SaleReportsController.GetSalesReport),
            nameof(SaleReportsController.DownloadReport),
            nameof(SaleReportsController.GetTopSellingDrugs),
            nameof(SaleReportsController.GetPendingPayments)
        }));

        foreach (var method in publicMethods)
        {
            var authAttr = method.GetCustomAttribute<AuthorizeAttribute>();
            Assert.That(authAttr, Is.Not.Null, $"Action {method.Name} must have [Authorize].");
            Assert.That(authAttr!.Roles, Is.EqualTo(UserRoles.Admin), $"Action {method.Name} must restrict access to Admin.");
        }

        // Verify expected routes & removed parameters
        var topMethod = controllerType.GetMethod(nameof(SaleReportsController.GetTopSellingDrugs))!;
        Assert.That(topMethod.GetCustomAttribute<HttpGetAttribute>()?.Template, Is.EqualTo("top-selling-drugs"));
        Assert.That(topMethod.GetParameters().Select(p => p.Name), Is.EqualTo(new[] { "top" }));

        var downloadMethod = controllerType.GetMethod(nameof(SaleReportsController.DownloadReport))!;
        Assert.That(downloadMethod.GetCustomAttribute<HttpGetAttribute>()?.Template, Is.EqualTo("download"));
        Assert.That(downloadMethod.GetParameters().Select(p => p.Name), Is.EqualTo(new[] { "format" }));

        var pendingMethod = controllerType.GetMethod(nameof(SaleReportsController.GetPendingPayments))!;
        Assert.That(pendingMethod.GetCustomAttribute<HttpGetAttribute>()?.Template, Is.EqualTo("/api/payments/pending"));
        Assert.That(pendingMethod.GetParameters(), Is.Empty);
    }

    [Test]
    public async Task SaleReportsController_EndpointsReturnExpectedActionResults()
    {
        var mockService = new Mock<ISaleReportService>();
        mockService.Setup(s => s.GetSalesReportAsync(It.IsAny<DateTime?>(), It.IsAny<DateTime?>()))
            .ReturnsAsync(new ReportServiceResult<SalesReportSummaryDto>(
                ApiResponse<SalesReportSummaryDto>.SuccessResult(new SalesReportSummaryDto { TotalOrders = 3 }), 200));

        mockService.Setup(s => s.GetTopSellingDrugsAsync(5))
            .ReturnsAsync(new ReportServiceResult<IEnumerable<TopSellingDrugDto>>(
                ApiResponse<IEnumerable<TopSellingDrugDto>>.SuccessResult(new[] { new TopSellingDrugDto { DrugId = 1, QuantitySold = 10 } }), 200));

        mockService.Setup(s => s.DownloadReportAsync("csv"))
            .ReturnsAsync(new ReportServiceResult<(byte[], string, string)>(
                ApiResponse<(byte[], string, string)>.SuccessResult((new byte[] { 1, 2, 3 }, "SalesReport_1.csv", "text/csv")), 200));

        mockService.Setup(s => s.GetPendingPaymentsAsync())
            .ReturnsAsync(new ReportServiceResult<PendingPaymentsReportDto>(
                ApiResponse<PendingPaymentsReportDto>.SuccessResult(new PendingPaymentsReportDto { TotalPendingPayments = 1 }), 200));

        var controller = new SaleReportsController(mockService.Object);

        var salesRes = await controller.GetSalesReport(null, null) as ObjectResult;
        Assert.That(salesRes?.StatusCode, Is.EqualTo(200));

        var topRes = await controller.GetTopSellingDrugs(5) as ObjectResult;
        Assert.That(topRes?.StatusCode, Is.EqualTo(200));

        var fileRes = await controller.DownloadReport("csv") as FileContentResult;
        Assert.That(fileRes?.FileDownloadName, Is.EqualTo("SalesReport_1.csv"));
        Assert.That(fileRes?.ContentType, Is.EqualTo("text/csv"));

        var pendingRes = await controller.GetPendingPayments() as ObjectResult;
        Assert.That(pendingRes?.StatusCode, Is.EqualTo(200));
    }

    [Test]
    public async Task GetTopSellingDrugs_WhenOrderOrInventoryServiceFails_Returns503()
    {
        using var context = CreateDbContext();
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(false, null, "OrderService down"));

        var service = CreateService(context, orderClient);
        var orderFail = await service.GetTopSellingDrugsAsync();
        Assert.That(orderFail.StatusCode, Is.EqualTo(503));

        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, new List<InterServiceOrderDetailsDto>
            {
                new()
                {
                    OrderId = 1,
                    OrderDate = DateTime.UtcNow,
                    OrderStatus = OrderStatuses.PickedUp,
                    PaymentStatus = PaymentStatuses.Successful,
                    OrderItems = new() { new() { DrugId = 1, DrugName = "D", Quantity = 1, UnitPrice = 10m, UnitCost = null } }
                }
            }, null));

        var inventoryClient = new Mock<IInventoryDataClient>();
        inventoryClient.Setup(c => c.GetAllInventoryAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceInventoryDto>>(false, null, "Inventory down"));

        var service2 = CreateService(context, orderClient, inventoryClient);
        var invFail = await service2.GetTopSellingDrugsAsync();
        Assert.That(invFail.StatusCode, Is.EqualTo(503));
    }

    [Test]
    public async Task GetPendingPayments_EmptyResults_ReturnsZeroCountsAndAmounts()
    {
        using var context = CreateDbContext();
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, new List<InterServiceOrderDetailsDto>(), null));

        var paymentClient = new Mock<IPaymentDataClient>();
        paymentClient.Setup(c => c.GetAllPaymentsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServicePaymentDto>>(true, new List<InterServicePaymentDto>(), null));

        var service = CreateService(context, orderClient, paymentClient: paymentClient);
        var result = await service.GetPendingPaymentsAsync();

        Assert.That(result.StatusCode, Is.EqualTo(200));
        Assert.That(result.Response.Data!.TotalPendingPayments, Is.EqualTo(0));
        Assert.That(result.Response.Data.TotalPendingAmount, Is.EqualTo(0m));
        Assert.That(result.Response.Data.TotalFailedPayments, Is.EqualTo(0));
        Assert.That(result.Response.Data.TotalFailedAmount, Is.EqualTo(0m));
    }

    [Test]
    public async Task PaymentService_InternalEndpoint_ReturnsAllPayments_AndEnforcesInternalOnlyAuth()
    {
        var dbOpts = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        using var payDb = new PaymentDbContext(dbOpts);
        var repo = new PaymentRepository(payDb);
        await repo.AddAsync(new PaymentService.Models.Payment
        {
            OrderId = 50,
            Amount = 120m,
            PaymentMethod = "UPI",
            PaymentStatus = PaymentStatuses.Pending
        });

        var payService = new PaymentServiceClass(
            repo,
            new Mock<IOrderServiceClient>().Object,
            new TestHostEnvironment(),
            NullLogger<PaymentServiceClass>.Instance);

        var controller = new PaymentsController(payService);
        var actionResult = await controller.GetAllPaymentsInternal() as ObjectResult;
        Assert.That(actionResult?.StatusCode, Is.EqualTo(200));
        var payload = actionResult!.Value as Common.ApiResponse<IEnumerable<PaymentService.DTOs.PaymentResponseDto>>;
        Assert.That(payload!.Data!.Count(), Is.EqualTo(1));

        // Verify InternalOnlyAuthorize + ApiExplorerSettings(IgnoreApi = true)
        var method = typeof(PaymentsController).GetMethod(nameof(PaymentsController.GetAllPaymentsInternal))!;
        Assert.That(method.GetCustomAttribute<PaymentService.Security.InternalOnlyAuthorizeAttribute>(), Is.Not.Null);
        Assert.That(method.GetCustomAttribute<ApiExplorerSettingsAttribute>()?.IgnoreApi, Is.True);

        // Verify InternalOnlyAuthorize rejects Admin JWT
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [PaymentService.Security.InternalServiceConstants.SecretKeyConfig] = "Secret123!" })
            .Build();
        var sp = new ServiceCollection().AddSingleton<IConfiguration>(config).BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = sp };
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, Common.UserRoles.Admin) }, "Bearer"));
        var authCtx = new AuthorizationFilterContext(
            new ActionContext(httpContext, new RouteData(), new ActionDescriptor()),
            new List<IFilterMetadata>());
        await new PaymentService.Security.InternalOnlyAuthorizeAttribute().OnAuthorizationAsync(authCtx);
        Assert.That((authCtx.Result as ObjectResult)?.StatusCode, Is.EqualTo(403));
    }

    [Test]
    public async Task TypedHttpClients_SendInternalHeader_AndParseServiceResponses()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [InternalServiceConstants.SecretKeyConfig] = "UnitTestInternalKey!"
            })
            .Build();

        var handler = new StubHttpMessageHandler(req =>
        {
            Assert.That(req.Headers.GetValues(InternalServiceConstants.HeaderName).First(), Is.EqualTo("UnitTestInternalKey!"));
            if (req.RequestUri!.AbsolutePath == "/api/orders")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(ApiResponse<List<InterServiceOrderDetailsDto>>.SuccessResult(new List<InterServiceOrderDetailsDto>
                    {
                        new() { OrderId = 1, TotalAmount = 50m, OrderStatus = OrderStatuses.PickedUp }
                    }))
                };
            }
            if (req.RequestUri.AbsolutePath == "/api/payments/internal")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(ApiResponse<List<InterServicePaymentDto>>.SuccessResult(new List<InterServicePaymentDto>
                    {
                        new() { PaymentId = 9, OrderId = 1, Amount = 50m, PaymentStatus = PaymentStatuses.Pending, PaymentMethod = "UPI" }
                    }))
                };
            }
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        });

        var orderHttp = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5003") };
        var orderClient = new OrderDataClient(orderHttp, config, NullLogger<OrderDataClient>.Instance);
        var ordersRes = await orderClient.GetAllOrdersAsync();
        Assert.That(ordersRes.IsSuccess, Is.True);
        Assert.That(ordersRes.Data!.Count, Is.EqualTo(1));

        var payHttp = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5004") };
        var payClient = new PaymentDataClient(payHttp, config, NullLogger<PaymentDataClient>.Instance);
        var paysRes = await payClient.GetAllPaymentsAsync();
        Assert.That(paysRes.IsSuccess, Is.True);
        Assert.That(paysRes.Data![0].PaymentMethod, Is.EqualTo("UPI"));

        var invHttp = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5002") };
        var invClient = new InventoryDataClient(invHttp, config, NullLogger<InventoryDataClient>.Instance);
        var invRes = await invClient.GetAllInventoryAsync();
        Assert.That(invRes.IsSuccess, Is.False);
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_responder(request));
    }
}
