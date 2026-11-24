extern alias ApiGatewayAlias;
extern alias AuthServiceAlias;
extern alias InventoryServiceAlias;
extern alias OrderServiceAlias;
extern alias PaymentServiceAlias;
extern alias SaleReportServiceAlias;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using NUnit.Framework;
using PharmacyManagement.Common.Models;
using PharmacyManagement.Common.Security;

using AuthDbContext = AuthServiceAlias::AuthService.Data.AuthDbContext;
using AuthResponseDto = AuthServiceAlias::AuthService.DTOs.AuthResponseDto;
using InventoryDbContext = InventoryServiceAlias::InventoryService.Data.InventoryDbContext;
using InventoryDto = InventoryServiceAlias::InventoryService.DTOs.InventoryDto;
using CreateInventoryStockDto = InventoryServiceAlias::InventoryService.DTOs.CreateInventoryStockDto;
using SupplierModel = InventoryServiceAlias::InventoryService.Models.Supplier;
using OrderDbContext = OrderServiceAlias::OrderService.Data.OrderDbContext;
using CreateOrderDto = OrderServiceAlias::OrderService.DTOs.CreateOrderDto;
using CreateOrderItemDto = OrderServiceAlias::OrderService.DTOs.CreateOrderItemDto;
using OrderResponseDto = OrderServiceAlias::OrderService.DTOs.OrderResponseDto;
using DrugValidationDto = OrderServiceAlias::OrderService.DTOs.DrugValidationDto;
using InterServiceDeductStockRequest = OrderServiceAlias::OrderService.DTOs.InterServiceDeductStockRequest;
using IOrderInventoryClient = OrderServiceAlias::OrderService.Services.IInventoryServiceClient;
using PaymentDbContext = PaymentServiceAlias::PaymentService.Data.PaymentDbContext;
using SimulatePaymentDto = PaymentServiceAlias::PaymentService.DTOs.SimulatePaymentDto;
using OrderLookupResult = PaymentServiceAlias::PaymentService.DTOs.OrderLookupResult;
using OrderValidationResultDto = PaymentServiceAlias::PaymentService.DTOs.OrderValidationResultDto;
using IPaymentOrderClient = PaymentServiceAlias::PaymentService.Services.IOrderServiceClient;
using SaleReportDbContext = SaleReportServiceAlias::SaleReportService.Data.SaleReportDbContext;
using GenerateSaleReportRequestDto = SaleReportServiceAlias::SaleReportService.DTOs.GenerateSaleReportRequestDto;
using SaleReportDto = SaleReportServiceAlias::SaleReportService.DTOs.SaleReportDto;
using InterServiceOrderDetailsDto = SaleReportServiceAlias::SaleReportService.DTOs.InterServiceOrderDetailsDto;
using InterServiceOrderItemDto = SaleReportServiceAlias::SaleReportService.DTOs.InterServiceOrderItemDto;
using InterServiceInventoryRecordDto = SaleReportServiceAlias::SaleReportService.DTOs.InterServiceInventoryRecordDto;
using IOrderReportClient = SaleReportServiceAlias::SaleReportService.Services.IOrderReportClient;
using IInventoryReportClient = SaleReportServiceAlias::SaleReportService.Services.IInventoryReportClient;

namespace PMS.IntegrationTests;

internal static class IntegrationTestConfig
{
    public const string TestJwtSecret = "IntegrationTest_JwtSecretKey_MustBeAtLeast32Chars_2026!";
    public const string TestInternalKey = "IntegrationTest_InternalKey_2026!";

    public static Dictionary<string, string?> GetSettings(string dbName) => new()
    {
        ["ConnectionStrings:DefaultConnection"] = $"Server=(localdb)\\MSSQLLocalDB;Database={dbName};Trusted_Connection=True;",
        ["JwtSettings:SecretKey"] = TestJwtSecret,
        ["JwtSettings:Issuer"] = "PharmacyManagementAuthService",
        ["JwtSettings:Audience"] = "PharmacyManagementMicroservices",
        ["InternalService:SecretKey"] = TestInternalKey
    };

    public static void ReplaceDbContextWithInMemory<TContext>(IServiceCollection services, string dbName)
        where TContext : DbContext
    {
        services.RemoveAll<DbContextOptions<TContext>>();
        services.RemoveAll<IDbContextOptionsConfiguration<TContext>>();
        services.AddDbContext<TContext>(options => options.UseInMemoryDatabase(dbName));
    }

    public static string GenerateAdminToken(int userId = 1) =>
        JwtTokenGenerator.GenerateToken(userId, "System Administrator", "admin@pharmacy.com", UserRoles.Admin,
            new JwtSettings { SecretKey = TestJwtSecret });

    public static string GenerateDoctorToken(int userId = 2) =>
        JwtTokenGenerator.GenerateToken(userId, "Dr. Robert Smith", "doctor@pharmacy.com", UserRoles.Doctor,
            new JwtSettings { SecretKey = TestJwtSecret });
}

[TestFixture]
public class MicroserviceApiIntegrationTests
{
    [Test]
    public async Task AuthApi_LoginSeededAdminAndRejectUnauthorizedUsersList()
    {
        using var factory = new WebApplicationFactory<AuthServiceAlias::Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, cfg) =>
                    cfg.AddInMemoryCollection(IntegrationTestConfig.GetSettings($"AuthInt_{Guid.NewGuid()}")));
                builder.ConfigureServices(services =>
                    IntegrationTestConfig.ReplaceDbContextWithInMemory<AuthDbContext>(services, $"AuthDb_{Guid.NewGuid()}"));
            });

        using var client = factory.CreateClient();

        var unauthUsersResponse = await client.GetAsync("/api/auth/users");
        Assert.That(unauthUsersResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "admin@pharmacy.com",
            password = "Admin@123",
            role = 0
        });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var loginPayload = await loginResponse.Content.ReadFromJsonAsync<ApiResponse<AuthResponseDto>>();
        Assert.That(loginPayload, Is.Not.Null);
        Assert.That(loginPayload!.Success, Is.True);
        Assert.That(loginPayload.Data!.Token, Is.Not.Empty);
    }

    [Test]
    public async Task InventoryApi_GetAndPostInward_ReturnsSeededRecordsAndCreated201()
    {
        using var factory = new WebApplicationFactory<InventoryServiceAlias::Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, cfg) =>
                    cfg.AddInMemoryCollection(IntegrationTestConfig.GetSettings($"InvInt_{Guid.NewGuid()}")));
                builder.ConfigureServices(services =>
                    IntegrationTestConfig.ReplaceDbContextWithInMemory<InventoryDbContext>(services, $"InvDb_{Guid.NewGuid()}"));
            });

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", IntegrationTestConfig.GenerateAdminToken());

        var getResponse = await client.GetAsync("/api/inventory");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var getBody = await getResponse.Content.ReadFromJsonAsync<ApiResponse<List<InventoryDto>>>();
        Assert.That(getBody!.Success, Is.True);
        Assert.That(getBody.Data, Has.Count.EqualTo(3));

        var postResponse = await client.PostAsJsonAsync("/api/inventory/inward", new CreateInventoryStockDto
        {
            SupplierId = 1,
            DrugId = 1,
            PurchasePrice = 6.25m,
            QuantitySupplied = 25
        });
        Assert.That(postResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var missingRefResponse = await client.PostAsJsonAsync("/api/inventory/inward", new CreateInventoryStockDto
        {
            SupplierId = 9999,
            DrugId = 1,
            PurchasePrice = 6.25m,
            QuantitySupplied = 10
        });
        Assert.That(missingRefResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task OrderApi_CreateOrder_CreatesPendingOrderWithServerPricing()
    {
        var inventoryClientMock = new Mock<IOrderInventoryClient>();
        inventoryClientMock.Setup(c => c.GetDrugDetailsAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DrugValidationDto
            {
                DrugId = 1,
                DrugName = "Paracetamol 500mg",
                Price = 9.99m,
                Quantity = 100,
                IsAvailable = true,
                ExpiryDate = DateTime.UtcNow.AddYears(1)
            });
        inventoryClientMock.Setup(c => c.GetLatestPurchasePriceAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(5.50m);
        inventoryClientMock.Setup(c => c.DeductStockAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        using var factory = new WebApplicationFactory<OrderServiceAlias::Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, cfg) =>
                    cfg.AddInMemoryCollection(IntegrationTestConfig.GetSettings($"OrderInt_{Guid.NewGuid()}")));
                builder.ConfigureServices(services =>
                {
                    IntegrationTestConfig.ReplaceDbContextWithInMemory<OrderDbContext>(services, $"OrderDb_{Guid.NewGuid()}");
                    services.RemoveAll<IOrderInventoryClient>();
                    services.AddSingleton(inventoryClientMock.Object);
                });
            });

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", IntegrationTestConfig.GenerateDoctorToken(2));

        var response = await client.PostAsJsonAsync("/api/orders", new CreateOrderDto
        {
            Items = new List<CreateOrderItemDto>
            {
                new() { DrugId = 1, DrugName = "Paracetamol 500mg", Quantity = 2, UnitPrice = 9.99m }
            }
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var payload = await response.Content.ReadFromJsonAsync<ApiResponse<OrderResponseDto>>();
        Assert.That(payload!.Success, Is.True);
        Assert.That(payload.Data!.TotalAmount, Is.EqualTo(19.98m));
    }

    [Test]
    public async Task PaymentApi_SimulatePayment_ValidatesOrderAndReturnsOk()
    {
        var orderClientMock = new Mock<IPaymentOrderClient>();
        orderClientMock.Setup(c => c.GetOrderForValidationAsync(3, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderLookupResult
            {
                Found = true,
                Order = new OrderValidationResultDto
                {
                    OrderId = 3,
                    DoctorID = 2,
                    TotalAmount = 31.50m,
                    Status = OrderStatuses.Pending
                }
            });
        orderClientMock.Setup(c => c.UpdateOrderStatusToVerifiedAsync(3, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        using var factory = new WebApplicationFactory<PaymentServiceAlias::Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, cfg) =>
                    cfg.AddInMemoryCollection(IntegrationTestConfig.GetSettings($"PayInt_{Guid.NewGuid()}")));
                builder.ConfigureServices(services =>
                {
                    IntegrationTestConfig.ReplaceDbContextWithInMemory<PaymentDbContext>(services, $"PayDb_{Guid.NewGuid()}");
                    services.RemoveAll<IPaymentOrderClient>();
                    services.AddSingleton(orderClientMock.Object);
                });
            });

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", IntegrationTestConfig.GenerateDoctorToken(2));

        var response = await client.PostAsJsonAsync("/api/payments/simulate", new SimulatePaymentDto
        {
            OrderId = 3,
            Amount = 31.50m,
            PaymentMethod = "UPI",
            SimulateFailure = false
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task SaleReportApi_GenerateReport_UsesActualOrderAndInventoryData()
    {
        var orderClientMock = new Mock<IOrderReportClient>();
        orderClientMock.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, new List<InterServiceOrderDetailsDto>
            {
                new()
                {
                    OrderId = 1,
                    OrderDate = DateTime.UtcNow.AddHours(-1),
                    Status = OrderStatuses.PickedUp,
                    TotalAmount = 20.00m,
                    OrderItems = new List<InterServiceOrderItemDto>
                    {
                        new() { DrugId = 1, DrugName = "Paracetamol 500mg", Quantity = 2, UnitPrice = 10.00m, PurchasePrice = 5.50m }
                    }
                }
            }, (string?)null));

        var inventoryClientMock = new Mock<IInventoryReportClient>();
        inventoryClientMock.Setup(c => c.GetInventoryRecordsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, new List<InterServiceInventoryRecordDto>(), (string?)null));

        using var factory = new WebApplicationFactory<SaleReportServiceAlias::Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, cfg) =>
                    cfg.AddInMemoryCollection(IntegrationTestConfig.GetSettings($"ReportInt_{Guid.NewGuid()}")));
                builder.ConfigureServices(services =>
                {
                    IntegrationTestConfig.ReplaceDbContextWithInMemory<SaleReportDbContext>(services, $"ReportDb_{Guid.NewGuid()}");
                    services.RemoveAll<IOrderReportClient>();
                    services.RemoveAll<IInventoryReportClient>();
                    services.AddSingleton(orderClientMock.Object);
                    services.AddSingleton(inventoryClientMock.Object);
                });
            });

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", IntegrationTestConfig.GenerateAdminToken());

        var response = await client.PostAsJsonAsync("/api/salereports/generate", new GenerateSaleReportRequestDto
        {
            ReportType = ReportTypes.Daily
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var payload = await response.Content.ReadFromJsonAsync<ApiResponse<SaleReportDto>>();
        Assert.That(payload!.Success, Is.True);
        Assert.That(payload.Data!.TotalRevenue, Is.EqualTo(20.00m));
        Assert.That(payload.Data.Profit, Is.EqualTo(9.00m));
    }

    [Test]
    public async Task ApiGateway_HealthLiveIsOk_AndHealthReadyReturns503WhenDownstreamUnavailable()
    {
        using var factory = new WebApplicationFactory<ApiGatewayAlias::Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ReverseProxy:Clusters:auth-cluster:Destinations:destination1:Address"] = "http://127.0.0.1:59991"
                }));
            });

        using var client = factory.CreateClient();

        var liveResponse = await client.GetAsync("/health/live");
        Assert.That(liveResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var readyResponse = await client.GetAsync("/health/ready");
        Assert.That(readyResponse.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
    }
}

[TestFixture]
public class SqlServerDatabaseIntegrationTests
{
    /// <summary>
    /// Opt-in SQL Server 2022 migration and transaction test.
    /// Set environment variable PMS_TEST_SQLSERVER_CONNECTION_STRING to a dedicated isolated test database before running.
    /// Example: Server=(localdb)\MSSQLLocalDB;Database=Pharmacy_InventoryDB_Test;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=True
    /// </summary>
    [Test]
    public async Task InventoryDbContext_SqlServerMigrationsAndAtomicTransactionRollback_WorkAsExpected()
    {
        var testConnectionString = Environment.GetEnvironmentVariable("PMS_TEST_SQLSERVER_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(testConnectionString))
        {
            Assert.Ignore("Skipping SQL Server integration test: PMS_TEST_SQLSERVER_CONNECTION_STRING is not configured.");
        }

        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseSqlServer(testConnectionString)
            .Options;

        await using var context = new InventoryDbContext(options);
        await context.Database.MigrateAsync();

        await using var transaction = await context.Database.BeginTransactionAsync();
        var supplier = new SupplierModel
        {
            SupplierName = "SQL Test Supplier",
            Email = "sqltest@example.com",
            PhoneNumber = "+1555000999",
            Address = "1 Test St"
        };
        context.Suppliers.Add(supplier);
        await context.SaveChangesAsync();
        await transaction.RollbackAsync();

        var exists = await context.Suppliers.AnyAsync(s => s.Email == "sqltest@example.com");
        Assert.That(exists, Is.False);
    }
}
