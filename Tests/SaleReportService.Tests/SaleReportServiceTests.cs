using System.Text;
using Microsoft.Extensions.Logging;
using Moq;
using NUnit.Framework;
using PharmacyManagement.Common.Models;
using SaleReportService.DTOs;
using SaleReportService.Models;
using SaleReportService.Repositories;
using SaleReportService.Services;

namespace SaleReportService.Tests;

[TestFixture]
public class SaleReportServiceTests
{
    private Mock<ISaleReportRepository> _reportRepoMock = null!;
    private Mock<IOrderReportClient> _orderClientMock = null!;
    private Mock<IInventoryReportClient> _inventoryClientMock = null!;
    private Mock<ILogger<SaleReportServiceClass>> _loggerMock = null!;
    private SaleReportServiceClass _saleReportService = null!;

    [SetUp]
    public void SetUp()
    {
        _reportRepoMock = new Mock<ISaleReportRepository>();
        _orderClientMock = new Mock<IOrderReportClient>();
        _inventoryClientMock = new Mock<IInventoryReportClient>();
        _loggerMock = new Mock<ILogger<SaleReportServiceClass>>();

        _saleReportService = new SaleReportServiceClass(
            _reportRepoMock.Object,
            _orderClientMock.Object,
            _inventoryClientMock.Object,
            _loggerMock.Object);
    }

    [Test]
    public async Task GenerateReportAsync_CompletedOrdersWithActualPurchaseCosts_CalculatesExactRevenueCostAndProfit()
    {
        // Arrange
        var from = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc);

        _reportRepoMock.Setup(r => r.FindDuplicateAsync(ReportTypes.Monthly, from, to)).ReturnsAsync((SaleReport?)null);

        var orders = new List<InterServiceOrderDetailsDto>
        {
            new()
            {
                OrderId = 1,
                OrderDate = new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc),
                Status = OrderStatuses.Verified,
                TotalAmount = 56.98m, // (2 * 9.99) + (2 * 18.50)
                OrderItems = new List<InterServiceOrderItemDto>
                {
                    new() { DrugId = 1, DrugName = "Paracetamol 500mg", Quantity = 2, UnitPrice = 9.99m, PurchasePrice = 5.50m },
                    new() { DrugId = 2, DrugName = "Amoxicillin 250mg", Quantity = 2, UnitPrice = 18.50m, PurchasePrice = null } // falls back to Inventory
                }
            },
            new()
            {
                OrderId = 2,
                OrderDate = new DateTime(2026, 11, 20, 18, 30, 0, DateTimeKind.Utc), // Included on ToDate end-of-day!
                Status = OrderStatuses.PickedUp,
                TotalAmount = 24.00m,
                OrderItems = new List<InterServiceOrderItemDto>
                {
                    new() { DrugId = 3, DrugName = "Ibuprofen 400mg", Quantity = 2, UnitPrice = 12.00m, PurchasePrice = 7.00m }
                }
            },
            new()
            {
                OrderId = 3,
                OrderDate = new DateTime(2026, 11, 12, 0, 0, 0, DateTimeKind.Utc),
                Status = OrderStatuses.Cancelled, // Excluded!
                TotalAmount = 100.00m,
                OrderItems = new List<InterServiceOrderItemDto>()
            },
            new()
            {
                OrderId = 4,
                OrderDate = new DateTime(2026, 10, 25, 0, 0, 0, DateTimeKind.Utc), // Outside date range!
                Status = OrderStatuses.PickedUp,
                TotalAmount = 999.00m,
                OrderItems = new List<InterServiceOrderItemDto>()
            }
        };

        var inventoryRecords = new List<InterServiceInventoryRecordDto>
        {
            new() { DrugId = 2, PurchasePrice = 11.00m, QuantitySupplied = 150, SupplyDate = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc) }
        };

        _orderClientMock.Setup(c => c.GetAllOrdersAsync(default)).ReturnsAsync((true, orders, (string?)null));
        _inventoryClientMock.Setup(c => c.GetInventoryRecordsAsync(default)).ReturnsAsync((true, inventoryRecords, (string?)null));
        _reportRepoMock.Setup(r => r.AddAsync(It.IsAny<SaleReport>())).ReturnsAsync((SaleReport sr) =>
        {
            sr.SaleReportId = 10;
            return sr;
        });

        // Act
        var result = await _saleReportService.GenerateReportAsync(new GenerateSaleReportRequestDto
        {
            ReportType = ReportTypes.Monthly,
            FromDate = from,
            ToDate = to
        });

        // Assert
        // Revenue: 56.98 + 24.00 = 80.98
        // Cost: (2 * 5.50) + (2 * 11.00) + (2 * 7.00) = 11.00 + 22.00 + 14.00 = 47.00
        // Profit: 80.98 - 47.00 = 33.98
        Assert.That(result.Success, Is.True);
        Assert.That(result.Data, Is.Not.Null);
        Assert.That(result.Data!.TotalOrders, Is.EqualTo(2));
        Assert.That(result.Data.TotalRevenue, Is.EqualTo(80.98m));
        Assert.That(result.Data.Profit, Is.EqualTo(33.98m));
    }

    [Test]
    public async Task GenerateReportAsync_InvalidDateRange_ReturnsFailure()
    {
        // Act
        var result = await _saleReportService.GenerateReportAsync(new GenerateSaleReportRequestDto
        {
            ReportType = ReportTypes.Daily,
            FromDate = new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc),
            ToDate = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc)
        });

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("start date"));
        _reportRepoMock.Verify(r => r.AddAsync(It.IsAny<SaleReport>()), Times.Never);
    }

    [Test]
    public async Task GenerateReportAsync_NoCompletedOrders_ReturnsZeroReport()
    {
        // Arrange
        var from = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc);

        _reportRepoMock.Setup(r => r.FindDuplicateAsync(ReportTypes.Weekly, from, to)).ReturnsAsync((SaleReport?)null);
        _orderClientMock.Setup(c => c.GetAllOrdersAsync(default)).ReturnsAsync((true, new List<InterServiceOrderDetailsDto>
        {
            new() { OrderId = 1, OrderDate = from.AddDays(1), Status = OrderStatuses.Pending, TotalAmount = 50m }
        }, (string?)null));
        _inventoryClientMock.Setup(c => c.GetInventoryRecordsAsync(default)).ReturnsAsync((true, new List<InterServiceInventoryRecordDto>(), (string?)null));
        _reportRepoMock.Setup(r => r.AddAsync(It.IsAny<SaleReport>())).ReturnsAsync((SaleReport sr) => sr);

        // Act
        var result = await _saleReportService.GenerateReportAsync(new GenerateSaleReportRequestDto
        {
            ReportType = ReportTypes.Weekly,
            FromDate = from,
            ToDate = to
        });

        // Assert
        Assert.That(result.Success, Is.True);
        Assert.That(result.Data!.TotalOrders, Is.EqualTo(0));
        Assert.That(result.Data.TotalRevenue, Is.EqualTo(0m));
        Assert.That(result.Data.Profit, Is.EqualTo(0m));
    }

    [Test]
    public async Task GenerateReportAsync_OrderServiceCommunicationFails_DoesNotSilentlyReturnZero()
    {
        // Arrange
        var from = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc);

        _reportRepoMock.Setup(r => r.FindDuplicateAsync(ReportTypes.Daily, from, to)).ReturnsAsync((SaleReport?)null);
        _orderClientMock.Setup(c => c.GetAllOrdersAsync(default)).ReturnsAsync((false, new List<InterServiceOrderDetailsDto>(), "OrderService returned HTTP 401"));
        _inventoryClientMock.Setup(c => c.GetInventoryRecordsAsync(default)).ReturnsAsync((true, new List<InterServiceInventoryRecordDto>(), (string?)null));

        // Act
        var result = await _saleReportService.GenerateReportAsync(new GenerateSaleReportRequestDto
        {
            ReportType = ReportTypes.Daily,
            FromDate = from,
            ToDate = to
        });

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("OrderService"));
        _reportRepoMock.Verify(r => r.AddAsync(It.IsAny<SaleReport>()), Times.Never);
    }

    [Test]
    public async Task GenerateReportAsync_DuplicateReport_IsRejected()
    {
        // Arrange
        var from = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

        _reportRepoMock.Setup(r => r.FindDuplicateAsync(ReportTypes.Daily, from, to)).ReturnsAsync(new SaleReport
        {
            SaleReportId = 42,
            ReportType = ReportTypes.Daily,
            FromDate = from,
            ToDate = to
        });

        // Act
        var result = await _saleReportService.GenerateReportAsync(new GenerateSaleReportRequestDto
        {
            ReportType = ReportTypes.Daily,
            FromDate = from,
            ToDate = to
        });

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("already exists"));
        _reportRepoMock.Verify(r => r.AddAsync(It.IsAny<SaleReport>()), Times.Never);
    }

    [Test]
    public async Task GetProfitAnalysisAsync_HistoricalOrderItemCostVsLaterInventoryBatch_PreservesOrderTimeCost()
    {
        // Arrange
        var orderDate = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc);
        var orders = new List<InterServiceOrderDetailsDto>
        {
            new()
            {
                OrderId = 1,
                OrderDate = orderDate,
                Status = OrderStatuses.PickedUp,
                TotalAmount = 40.00m,
                OrderItems = new List<InterServiceOrderItemDto>
                {
                    new() { DrugId = 1, DrugName = "Paracetamol 500mg", Quantity = 4, UnitPrice = 10.00m, PurchasePrice = 5.00m }
                }
            }
        };

        // Later batch has a higher purchase price of 8.00m, which must NOT overwrite the historical 5.00m cost
        var inventoryRecords = new List<InterServiceInventoryRecordDto>
        {
            new() { DrugId = 1, PurchasePrice = 8.00m, QuantitySupplied = 100, SupplyDate = orderDate.AddDays(5) }
        };

        _orderClientMock.Setup(c => c.GetAllOrdersAsync(default)).ReturnsAsync((true, orders, (string?)null));
        _inventoryClientMock.Setup(c => c.GetInventoryRecordsAsync(default)).ReturnsAsync((true, inventoryRecords, (string?)null));

        // Act
        var result = await _saleReportService.GetProfitAnalysisAsync();

        // Assert
        Assert.That(result.Success, Is.True);
        Assert.That(result.Data!.TotalRevenue, Is.EqualTo(40.00m));
        Assert.That(result.Data.TotalCostOfGoods, Is.EqualTo(20.00m)); // 4 * 5.00
        Assert.That(result.Data.NetProfit, Is.EqualTo(20.00m));
    }

    [Test]
    public async Task ExportCsvAsync_ExistingReport_ReturnsFormattedCsvContent()
    {
        // Arrange
        _reportRepoMock.Setup(r => r.GetByIdAsync(5)).ReturnsAsync(new SaleReport
        {
            SaleReportId = 5,
            ReportType = ReportTypes.Monthly,
            FromDate = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
            ToDate = new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc),
            TotalOrders = 2,
            TotalRevenue = 100.00m,
            Profit = 40.00m,
            GeneratedDate = new DateTime(2026, 11, 21, 8, 0, 0, DateTimeKind.Utc)
        });

        // Act
        var export = await _saleReportService.ExportCsvAsync(5);

        // Assert
        Assert.That(export, Is.Not.Null);
        Assert.That(export!.Value.ContentType, Is.EqualTo("text/csv"));
        var csvText = Encoding.UTF8.GetString(export.Value.FileBytes);
        Assert.That(csvText, Does.Contain("SaleReportId,ReportType,FromDate,ToDate,TotalOrders,TotalRevenue,Profit,ProfitMarginPercent,GeneratedDate"));
        Assert.That(csvText, Does.Contain("5,Monthly,2026-11-01,2026-11-20,2,100.00,40.00,40.00%"));
    }
}
