using System.ComponentModel.DataAnnotations;
using System.Text;
using AuthService.Controllers;
using AuthService.Data;
using AuthService.DTOs;
using AuthService.Repositories;
using AuthService.Security;
using Common;
using InventoryService.Data;
using InventoryService.DTOs;
using InventoryService.Models;
using InventoryService.Repositories;
using InventoryService.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using OrderService.Data;
using OrderService.DTOs;
using OrderService.Repositories;
using OrderService.Services;
using PaymentService.Data;
using PaymentService.DTOs;
using PaymentService.Repositories;
using PaymentService.Services;
using SaleReportService.Data;
using SaleReportService.DTOs;
using SaleReportService.Repositories;
using SaleReportService.Services;
using AuthSvc = AuthService.Services.AuthService;

namespace PharmacyManagement.Tests;

[TestFixture]
public class NegativeValidationTests
{
    private static AuthDbContext CreateAuthDb() =>
        new(new DbContextOptionsBuilder<AuthDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static InventoryDbContext CreateInventoryDb() =>
        new(new DbContextOptionsBuilder<InventoryDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static OrderDbContext CreateOrderDb() =>
        new(new DbContextOptionsBuilder<OrderDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static PaymentDbContext CreatePaymentDb() =>
        new(new DbContextOptionsBuilder<PaymentDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static SaleReportDbContext CreateSaleReportDb() =>
        new(new DbContextOptionsBuilder<SaleReportDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static AuthSvc CreateAuthService(AuthDbContext db) =>
        new(new UserRepository(db), new JwtSettings
        {
            SecretKey = "TestJwtSecretKey_MustBeAtLeast32CharactersLong!",
            Issuer = "TestIssuer",
            Audience = "TestAudience",
            ExpiryMinutes = 60
        });

    private static bool ValidateDto(object dto) =>
        Validator.TryValidateObject(dto, new ValidationContext(dto), new List<ValidationResult>(), validateAllProperties: true);

    [Test]
    public async Task Auth_ValidatesAllowedDomains_Names_IndianPhones_Passwords_AndDuplicateEmail()
    {
        using var db = CreateAuthDb();
        var service = CreateAuthService(db);
        var controller = new AuthController(service);

        // 1. All 5 allowed email domains succeed
        foreach (var domain in new[] { "pharmacy.com", "gmail.com", "yahoo.com", "capgemini.com", "outlook.com" })
        {
            var ok = await service.RegisterAsync(new RegisterDto
            {
                Name = "Chikoti Lahari",
                Email = $"  User.{domain.Split('.')[0]}@{domain.ToUpperInvariant()}  ",
                PhoneNumber = "9876543210",
                Password = "StrongPass@123"
            });
            Assert.That(ok.Data, Is.Not.Null, $"Expected domain '{domain}' to succeed.");
        }
        int validCount = await db.Users.CountAsync();
        Assert.That(validCount, Is.EqualTo(5));

        // 2. Invalid names
        foreach (var badName in new[] { "", "   ", "La", "Lahari123", "Lahari@123", "Sai   Kumar", "Lahari 😀" })
        {
            var dto = new RegisterDto { Name = badName, Email = "test@gmail.com", PhoneNumber = "9876543210", Password = "StrongPass@123" };
            Assert.That(ValidateDto(dto), Is.False, $"DTO should reject name '{badName}'");
            Assert.That((await service.RegisterAsync(dto)).Data, Is.Null);
        }

        // 3. Invalid / unsupported emails
        foreach (var badEmail in new[] { "lahari@gmail", "lahari@unknown.com", "lahari@gmail.com.fake", "lahari@mail.gmail.com", "lahari@@gmail.com", "lahari@gmail..com" })
        {
            var dto = new RegisterDto { Name = "Lahari", Email = badEmail, PhoneNumber = "9876543210", Password = "StrongPass@123" };
            Assert.That(ValidateDto(dto), Is.False, $"DTO should reject email '{badEmail}'");
            Assert.That((await service.RegisterAsync(dto)).Data, Is.Null);
        }

        // 4. Invalid Indian mobile numbers
        foreach (var badPhone in new[] { "987654321", "98765432101", "5123456789", "+919876543210", "98765 43210", "ABCDEFGHIJ" })
        {
            var dto = new RegisterDto { Name = "Lahari", Email = "test@gmail.com", PhoneNumber = badPhone, Password = "StrongPass@123" };
            Assert.That(ValidateDto(dto), Is.False, $"DTO should reject phone '{badPhone}'");
            Assert.That((await service.RegisterAsync(dto)).Data, Is.Null);
        }

        // 5. Weak passwords
        foreach (var badPwd in new[] { "", "password123", "PASSWORD@123", "Password@", "Password123", "Strong Pass@123", "Pass@1", "Aa1@" + new string('x', 65) })
        {
            var dto = new RegisterDto { Name = "Lahari", Email = "test@gmail.com", PhoneNumber = "9876543210", Password = badPwd };
            Assert.That(ValidateDto(dto), Is.False, $"DTO should reject password '{badPwd}'");
            Assert.That((await service.RegisterAsync(dto)).Data, Is.Null);
        }

        // 6. Duplicate email (case-insensitive) -> 409 Conflict in controller, no extra user created
        var dup = await controller.Register(new RegisterDto
        {
            Name = "Lahari",
            Email = "USER.GMAIL@GMAIL.COM",
            PhoneNumber = "8765432109",
            Password = "StrongPass@123"
        });
        Assert.That(dup, Is.InstanceOf<ConflictObjectResult>());
        Assert.That(await db.Users.CountAsync(), Is.EqualTo(validCount));
    }

    [Test]
    public async Task Drug_RejectsInvalidNames_Prices_Dates_Duplicates_AndMissingId()
    {
        using var db = CreateInventoryDb();
        var drugRepo = new DrugRepository(db);
        var supRepo = new SupplierRepository(db);
        var invRepo = new InventoryRepository(db);
        var drugService = new DrugService(drugRepo, NullLogger<DrugService>.Instance);
        var invService = new InventoryServiceClass(invRepo, drugRepo, supRepo, NullLogger<InventoryServiceClass>.Instance);
        var today = DateTime.UtcNow.Date;

        foreach (var badName in new[] { "", "   ", "12345", "Paracetamol@#$" })
        {
            Assert.That((await drugService.CreateDrugAsync(new CreateDrugDto
            {
                DrugName = badName,
                Price = 10m,
                ManufacturingDate = today.AddDays(-10),
                ExpiryDate = today.AddDays(90),
                Quantity = 50,
                MinimumStockQuantity = 10
            })).Data, Is.Null);
        }

        // Zero price, negative stock, default manufacturing date
        Assert.That((await drugService.CreateDrugAsync(new CreateDrugDto { DrugName = "Aspirin", Price = 0m, ManufacturingDate = today.AddDays(-5), ExpiryDate = today.AddDays(60), Quantity = 50, MinimumStockQuantity = 10 })).Data, Is.Null);
        Assert.That((await drugService.CreateDrugAsync(new CreateDrugDto { DrugName = "Aspirin", Price = 10m, ManufacturingDate = today.AddDays(-5), ExpiryDate = today.AddDays(60), Quantity = -5, MinimumStockQuantity = -1 })).Data, Is.Null);
        Assert.That((await drugService.CreateDrugAsync(new CreateDrugDto { DrugName = "Aspirin", Price = 10m, ManufacturingDate = default, ExpiryDate = today.AddDays(60), Quantity = 50, MinimumStockQuantity = 10 })).Data, Is.Null);

        // Valid drug + duplicate check
        var created = await drugService.CreateDrugAsync(new CreateDrugDto { DrugName = "Paracetamol 500mg", Price = 20m, ManufacturingDate = today.AddDays(-10), ExpiryDate = today.AddDays(90), Quantity = 50, MinimumStockQuantity = 10 });
        Assert.That(created.Data, Is.Not.Null);
        Assert.That((await drugService.CreateDrugAsync(new CreateDrugDto { DrugName = "  paracetamol 500mg ", Price = 20m, ManufacturingDate = today.AddDays(-10), ExpiryDate = today.AddDays(90), Quantity = 50, MinimumStockQuantity = 10 })).Data, Is.Null);

        // Selling price lower than latest purchase price
        var sup = await supRepo.AddAsync(new Supplier { SupplierName = "Apollo Supplies", Email = "apollo@pharmacy.com", PhoneNumber = "9876543210", Address = "100 Main Street" });
        await invService.AddInventoryStockAsync(new CreateInventoryStockDto { SupplierId = sup.SupplierId, DrugId = created.Data!.DrugId, PurchasePrice = 15m, QuantitySupplied = 20 });

        var lowerPrice = await drugService.UpdateDrugAsync(created.Data.DrugId, new UpdateDrugDto
        {
            DrugName = "Paracetamol 500mg",
            Price = 12m,
            ManufacturingDate = today.AddDays(-10),
            ExpiryDate = today.AddDays(90),
            Quantity = 70,
            MinimumStockQuantity = 10,
            IsAvailable = true
        });
        Assert.That(lowerPrice.Data, Is.Null);
        Assert.That(await drugService.DeleteDrugAsync(99999), Is.False);
    }

    [Test]
    public async Task SupplierAndInventory_RejectInvalidInputs_Duplicates_AndFutureSupplyDate()
    {
        using var db = CreateInventoryDb();
        var drugRepo = new DrugRepository(db);
        var supRepo = new SupplierRepository(db);
        var invRepo = new InventoryRepository(db);
        var supService = new SupplierService(supRepo);
        var invService = new InventoryServiceClass(invRepo, drugRepo, supRepo, NullLogger<InventoryServiceClass>.Instance);

        Assert.That((await supService.CreateSupplierAsync(new CreateSupplierDto { SupplierName = "   ", Email = "sup@pharmacy.com", PhoneNumber = "9876543210", Address = "123 Health Road" })).Data, Is.Null);
        Assert.That((await supService.CreateSupplierAsync(new CreateSupplierDto { SupplierName = "Pharma123", Email = "sup@pharmacy.com", PhoneNumber = "9876543210", Address = "123 Health Road" })).Data, Is.Null);
        Assert.That((await supService.CreateSupplierAsync(new CreateSupplierDto { SupplierName = "MedLife", Email = "bad@@email..com", PhoneNumber = "9876543210", Address = "123 Health Road" })).Data, Is.Null);
        Assert.That((await supService.CreateSupplierAsync(new CreateSupplierDto { SupplierName = "MedLife", Email = "med@pharmacy.com", PhoneNumber = "+919876543210", Address = "123 Health Road" })).Data, Is.Null);
        Assert.That((await supService.CreateSupplierAsync(new CreateSupplierDto { SupplierName = "MedLife", Email = "med@pharmacy.com", PhoneNumber = "9876543210", Address = "   " })).Data, Is.Null);

        var sup = await supService.CreateSupplierAsync(new CreateSupplierDto { SupplierName = "MedLife Pharma", Email = "medlife@pharmacy.com", PhoneNumber = "9876543210", Address = "123 Health Road" });
        Assert.That(sup.Data, Is.Not.Null);
        Assert.That((await supService.CreateSupplierAsync(new CreateSupplierDto { SupplierName = "MedLife Pharma", Email = "other@pharmacy.com", PhoneNumber = "8765432109", Address = "456 Other Road" })).Data, Is.Null);

        var drug = await drugRepo.AddAsync(new Drug { DrugName = "Cetirizine 10mg", Price = 10m, ManufacturingDate = DateTime.UtcNow.AddDays(-10), ExpiryDate = DateTime.UtcNow.AddYears(1), Quantity = 20, MinimumStockQuantity = 5, IsAvailable = true });

        Assert.That((await invService.AddInventoryStockAsync(new CreateInventoryStockDto { SupplierId = sup.Data!.SupplierId, DrugId = drug.DrugId, PurchasePrice = 5m, QuantitySupplied = 0 })).Data, Is.Null);
        Assert.That((await invService.AddInventoryStockAsync(new CreateInventoryStockDto { SupplierId = sup.Data.SupplierId, DrugId = drug.DrugId, PurchasePrice = -5m, QuantitySupplied = 10 })).Data, Is.Null);
        Assert.That((await invService.AddInventoryStockAsync(new CreateInventoryStockDto { SupplierId = sup.Data.SupplierId, DrugId = drug.DrugId, PurchasePrice = 5m, QuantitySupplied = 10, SupplyDate = DateTime.UtcNow.AddDays(2) })).Data, Is.Null);
        Assert.That((await invService.AddInventoryStockAsync(new CreateInventoryStockDto { SupplierId = 99999, DrugId = drug.DrugId, PurchasePrice = 5m, QuantitySupplied = 10 })).IsNotFound, Is.True);
        Assert.That((await drugRepo.GetByIdAsync(drug.DrugId))!.Quantity, Is.EqualTo(20));
    }

    [Test]
    public async Task OrderAndPayment_RejectInvalidQuantities_ExpiredInactive_Unavailable_AndSupportCashAndStatus()
    {
        using var orderDb = CreateOrderDb();
        var orderRepo = new OrderRepository(orderDb);
        var invClient = new Mock<IInventoryServiceClient>();
        var payClient = new Mock<IPaymentServiceClient>();
        payClient.Setup(p => p.CancelOrderPaymentsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentCancelResult(true, false, false, null));

        invClient.Setup(c => c.GetDrugDetailsAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DrugValidationDto { DrugId = 1, DrugName = "Valid Drug", Price = 10m, Quantity = 2000, IsAvailable = true, ExpiryDate = DateTime.UtcNow.AddMonths(6) });
        invClient.Setup(c => c.GetDrugDetailsAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DrugValidationDto { DrugId = 2, DrugName = "Expired Drug", Price = 10m, Quantity = 100, IsAvailable = true, ExpiryDate = DateTime.UtcNow.AddDays(-1) });
        invClient.Setup(c => c.GetDrugDetailsAsync(3, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DrugValidationDto { DrugId = 3, DrugName = "Inactive Drug", Price = 10m, Quantity = 100, IsAvailable = false, ExpiryDate = DateTime.UtcNow.AddMonths(6) });

        var orderService = new OrderServiceClass(orderRepo, invClient.Object, payClient.Object, NullLogger<OrderServiceClass>.Instance);

        Assert.That((await orderService.AddToCartAsync(2, null!)).StatusCode, Is.EqualTo(400));
        Assert.That((await orderService.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 0 })).StatusCode, Is.EqualTo(400));
        Assert.That((await orderService.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 1001 })).StatusCode, Is.EqualTo(400));
        Assert.That((await orderService.AddToCartAsync(2, new AddToCartDto { DrugId = 2, Quantity = 1 })).StatusCode, Is.EqualTo(400));
        Assert.That((await orderService.AddToCartAsync(2, new AddToCartDto { DrugId = 3, Quantity = 1 })).StatusCode, Is.EqualTo(400));

        var added = await orderService.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 600 });
        Assert.That((await orderService.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 500 })).StatusCode, Is.EqualTo(400));
        Assert.That((await orderService.UpdateCartItemAsync(2, added.Data!.Items[0].CartItemId, new UpdateCartItemDto { Quantity = 1001 })).StatusCode, Is.EqualTo(400));

        invClient.Setup(c => c.DeductStockWithCostsAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InterServiceDeductStockResult { Success = true, DrugCosts = new() { new() { DrugId = 1, Quantity = 600, TotalCost = 3000m, UnitCost = 5m } } });
        var checkout = await orderService.CheckoutAsync(2);
        Assert.That(checkout.StatusCode, Is.EqualTo(201));
        Assert.That((await orderService.CheckoutAsync(2)).StatusCode, Is.EqualTo(400));
        Assert.That((await orderService.MarkOrderAsPickedUpAsync(checkout.Data!.OrderId)).StatusCode, Is.EqualTo(409));

        // Payment negative & Cash/Status checks
        using var payDb = CreatePaymentDb();
        var payRepo = new PaymentRepository(payDb);
        var payOrderClient = new Mock<IOrderServiceClient>();
        var payService = new PaymentServiceClass(payRepo, payOrderClient.Object, new TestHostEnvironment { EnvironmentName = Environments.Development }, NullLogger<PaymentServiceClass>.Instance);

        Assert.That((await payService.SimulatePaymentAsync(null!, 2, UserRoles.Doctor)).StatusCode, Is.EqualTo(400));
        payOrderClient.Setup(c => c.GetCurrentPendingOrderForDoctorAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderLookupResult(false, false, true, null, "Unavailable"));
        Assert.That((await payService.SimulatePaymentAsync(new SimulatePaymentRequest { PaymentMethod = "Cash", Outcome = "Success" }, 2, UserRoles.Doctor)).StatusCode, Is.EqualTo(503));

        payOrderClient.Setup(c => c.GetCurrentPendingOrderForDoctorAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderLookupResult(true, false, false, new OrderValidationResultDto { OrderId = 15, DoctorID = 2, TotalAmount = 99.50m, OrderStatus = OrderStatuses.Pending, PaymentStatus = PaymentStatuses.Pending }, null));
        payOrderClient.Setup(c => c.GetOrderForValidationAsync(15, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderLookupResult(true, false, false, new OrderValidationResultDto { OrderId = 15, DoctorID = 2, TotalAmount = 99.50m, OrderStatus = OrderStatuses.Pending, PaymentStatus = PaymentStatuses.Pending }, null));
        payOrderClient.Setup(c => c.ConfirmOrderPaymentAsync(15, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderVerificationResult(true, false, false, null));

        var cashPay = await payService.SimulatePaymentAsync(new SimulatePaymentRequest { PaymentMethod = "Cash", Outcome = "Success" }, 2, UserRoles.Doctor);
        Assert.That(cashPay.StatusCode, Is.EqualTo(200));
        Assert.That(cashPay.Data!.PaymentMethod, Is.EqualTo("Cash"));

        var status = await payService.GetPaymentStatusByOrderIdAsync(15, 2, UserRoles.Doctor);
        Assert.That(status.StatusCode, Is.EqualTo(200));
        Assert.That(status.Data!.PaymentStatus, Is.EqualTo(PaymentStatuses.Successful));
    }

    [Test]
    public async Task SaleReport_RejectsInvalidDates_FutureDates_InvalidTop_UnsupportedFormat_AndHandlesEmptyCsv()
    {
        using var db = CreateSaleReportDb();
        var orderClient = new Mock<IOrderDataClient>();
        orderClient.Setup(c => c.GetAllOrdersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, new List<InterServiceOrderDetailsDto>(), null));

        var service = new SaleReportServiceClass(new SaleReportRepository(db), orderClient.Object, new Mock<IInventoryDataClient>().Object, new Mock<IPaymentDataClient>().Object, NullLogger<SaleReportServiceClass>.Instance);

        Assert.That((await service.GetSalesReportAsync(default(DateTime), DateTime.UtcNow.Date)).StatusCode, Is.EqualTo(400));
        Assert.That((await service.GetSalesReportAsync(DateTime.UtcNow.Date.AddDays(1), DateTime.UtcNow.Date.AddDays(5))).StatusCode, Is.EqualTo(400));
        Assert.That((await service.GetSalesReportAsync(DateTime.UtcNow.Date.AddYears(-6), DateTime.UtcNow.Date)).StatusCode, Is.EqualTo(400));
        Assert.That((await service.GetTopSellingDrugsAsync(0)).StatusCode, Is.EqualTo(400));
        Assert.That((await service.GetTopSellingDrugsAsync(101)).StatusCode, Is.EqualTo(400));
        Assert.That((await service.DownloadReportAsync("docx")).StatusCode, Is.EqualTo(400));

        var emptyReport = await service.GetSalesReportAsync(DateTime.UtcNow.Date.AddDays(-7), DateTime.UtcNow.Date);
        Assert.That(emptyReport.StatusCode, Is.EqualTo(200));
        var csv = await service.DownloadReportAsync("csv");
        Assert.That(csv.StatusCode, Is.EqualTo(200));
        Assert.That(Encoding.UTF8.GetString(csv.Data!.Value.FileBytes), Does.Contain("No item-level order breakdown records found"));
    }
}
