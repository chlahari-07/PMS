using System.Reflection;
using System.Security.Claims;
using Common;
using InventoryService.Controllers;
using InventoryService.Data;
using InventoryService.DTOs;
using InventoryService.Models;
using InventoryService.Repositories;
using InventoryService.Security;
using InventoryService.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace PharmacyManagement.Tests;

internal sealed class TestHostEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = Environments.Development;
    public string ApplicationName { get; set; } = "Tests";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}

[TestFixture]
public class InventoryServiceTests
{
    private static InventoryDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new InventoryDbContext(options);
    }

    [Test]
    public async Task DbInitializer_SeedsSuppliersAndInventories_EvenWhenDrugsAlreadyExist()
    {
        using var context = CreateDbContext();

        // Pre-populate only Drugs (simulating the previous partial DB state that caused early return)
        context.Drugs.AddRange(
            new Drug { DrugName = "Paracetamol 500mg", Price = 9.99m, ExpiryDate = DateTime.UtcNow.AddYears(1), Quantity = 200, IsAvailable = true },
            new Drug { DrugName = "Amoxicillin 250mg", Price = 18.50m, ExpiryDate = DateTime.UtcNow.AddYears(1), Quantity = 150, IsAvailable = true },
            new Drug { DrugName = "Ibuprofen 400mg", Price = 12.00m, ExpiryDate = DateTime.UtcNow.AddYears(1), Quantity = 300, IsAvailable = true }
        );
        await context.SaveChangesAsync();

        await DbInitializer.InitializeAsync(context, NullLogger.Instance, new TestHostEnvironment());

        Assert.That(await context.Suppliers.CountAsync(), Is.EqualTo(2));
        Assert.That(await context.Drugs.CountAsync(), Is.EqualTo(3));
        Assert.That(await context.Inventories.CountAsync(), Is.EqualTo(3));

        // Running again must be idempotent
        await DbInitializer.InitializeAsync(context, NullLogger.Instance, new TestHostEnvironment());
        Assert.That(await context.Suppliers.CountAsync(), Is.EqualTo(2));
        Assert.That(await context.Inventories.CountAsync(), Is.EqualTo(3));
    }

    [Test]
    public async Task GetAllInventory_ReturnsEmptyListWhenNoRecordsExist_AndDtosWhenPopulated()
    {
        using var context = CreateDbContext();
        var invRepo = new InventoryRepository(context);
        var drugRepo = new DrugRepository(context);
        var supRepo = new SupplierRepository(context);
        var service = new InventoryServiceClass(invRepo, drugRepo, supRepo, NullLogger<InventoryServiceClass>.Instance);
        var controller = new InventoryController(service, NullLogger<InventoryController>.Instance);

        var emptyAction = await controller.GetAllInventory() as OkObjectResult;
        Assert.That(emptyAction, Is.Not.Null);
        var emptyResp = emptyAction!.Value as IEnumerable<InventoryDto>;
        Assert.That(emptyResp, Is.Not.Null);
        Assert.That(emptyResp, Is.Empty);

        var supplier = await supRepo.AddAsync(new Supplier
        {
            SupplierName = "Apex",
            Email = "apex@test.com",
            PhoneNumber = "1234567890",
            Address = "100 Main St"
        });
        var drug = await drugRepo.AddAsync(new Drug
        {
            DrugName = "Paracetamol",
            Price = 10m,
            ExpiryDate = DateTime.UtcNow.AddYears(1),
            Quantity = 10,
            IsAvailable = true
        });

        await service.AddInventoryStockAsync(new CreateInventoryStockDto
        {
            SupplierId = supplier.SupplierId,
            DrugId = drug.DrugId,
            PurchasePrice = 5.50m,
            QuantitySupplied = 25
        });

        var populatedAction = await controller.GetAllInventory() as OkObjectResult;
        var populatedResp = populatedAction!.Value as IEnumerable<InventoryDto>;
        Assert.That(populatedResp!.Count(), Is.EqualTo(1));
        var item = populatedResp!.First();
        Assert.That(item.SupplierName, Is.EqualTo("Apex"));
        Assert.That(item.DrugName, Is.EqualTo("Paracetamol"));
        Assert.That(item.PurchasePrice, Is.EqualTo(5.50m));
        Assert.That(item.QuantitySupplied, Is.EqualTo(25));
    }

    [Test]
    public async Task InwardStock_Returns201Created_UpdatesDrugQuantity_AndValidatesReferences()
    {
        using var context = CreateDbContext();
        var invRepo = new InventoryRepository(context);
        var drugRepo = new DrugRepository(context);
        var supRepo = new SupplierRepository(context);
        var service = new InventoryServiceClass(invRepo, drugRepo, supRepo, NullLogger<InventoryServiceClass>.Instance);
        var controller = new InventoryController(service, NullLogger<InventoryController>.Instance);

        // Missing supplier -> 404
        var missingSupplierResult = await controller.AddInventoryStock(new CreateInventoryStockDto
        {
            SupplierId = 999,
            DrugId = 1,
            PurchasePrice = 5m,
            QuantitySupplied = 10
        });
        Assert.That(missingSupplierResult, Is.InstanceOf<NotFoundObjectResult>());

        var supplier = await supRepo.AddAsync(new Supplier
        {
            SupplierName = "BioCare",
            Email = "bio@test.com",
            PhoneNumber = "9876543210",
            Address = "200 Oak Ave"
        });
        var drug = await drugRepo.AddAsync(new Drug
        {
            DrugName = "Ibuprofen",
            Price = 12m,
            ExpiryDate = DateTime.UtcNow.AddYears(1),
            Quantity = 0,
            IsAvailable = false
        });

        // Invalid PurchasePrice -> 400
        var invalidPriceResult = await controller.AddInventoryStock(new CreateInventoryStockDto
        {
            SupplierId = supplier.SupplierId,
            DrugId = drug.DrugId,
            PurchasePrice = 0m,
            QuantitySupplied = 10
        });
        Assert.That(invalidPriceResult, Is.InstanceOf<BadRequestObjectResult>());

        // Valid inward stock -> 201 Created
        var createdResult = await controller.AddInventoryStock(new CreateInventoryStockDto
        {
            SupplierId = supplier.SupplierId,
            DrugId = drug.DrugId,
            PurchasePrice = 6.25m,
            QuantitySupplied = 40
        }) as CreatedAtActionResult;

        Assert.That(createdResult, Is.Not.Null);
        Assert.That(createdResult!.StatusCode, Is.EqualTo(StatusCodes.Status201Created));
        var payload = createdResult.Value as InventoryDto;
        Assert.That(payload, Is.Not.Null);
        Assert.That(payload!.SupplyDate, Is.GreaterThan(DateTime.UtcNow.AddMinutes(-5)));

        var updatedDrug = await drugRepo.GetByIdAsync(drug.DrugId);
        Assert.That(updatedDrug!.Quantity, Is.EqualTo(40));
        Assert.That(updatedDrug.IsAvailable, Is.True);
    }

    [Test]
    public async Task DeductStock_WithDuplicateDrugIdsExceedingStock_FailsAtomicallyWithoutPartialDeduction()
    {
        using var context = CreateDbContext();
        var drugRepo = new DrugRepository(context);
        var drugService = new DrugService(drugRepo, NullLogger<DrugService>.Instance);

        var drug = await drugRepo.AddAsync(new Drug
        {
            DrugName = "Amoxicillin",
            Price = 18.50m,
            ExpiryDate = DateTime.UtcNow.AddYears(1),
            Quantity = 100,
            IsAvailable = true
        });

        var result = await drugService.DeductStockAsync(new DeductStockRequestDto
        {
            Items = new List<DeductStockItemDto>
            {
                new() { DrugId = drug.DrugId, Quantity = 60 },
                new() { DrugId = drug.DrugId, Quantity = 60 }
            }
        });

        Assert.That(result.Data, Is.Null);
        var unchanged = await drugRepo.GetByIdAsync(drug.DrugId);
        Assert.That(unchanged!.Quantity, Is.EqualTo(100));
    }

    [Test]
    public async Task RestoreStock_FailsAtomically_WhenAnyDrugIsMissing()
    {
        using var context = CreateDbContext();
        var drugRepo = new DrugRepository(context);
        var drugService = new DrugService(drugRepo, NullLogger<DrugService>.Instance);

        var drug = await drugRepo.AddAsync(new Drug
        {
            DrugName = "Metformin",
            Price = 15.75m,
            ExpiryDate = DateTime.UtcNow.AddYears(1),
            Quantity = 50,
            IsAvailable = true
        });

        var result = await drugService.RestoreStockAsync(new DeductStockRequestDto
        {
            Items = new List<DeductStockItemDto>
            {
                new() { DrugId = drug.DrugId, Quantity = 10 },
                new() { DrugId = 9999, Quantity = 5 }
            }
        });

        Assert.That(result.Success, Is.False);
        var unchanged = await drugRepo.GetByIdAsync(drug.DrugId);
        Assert.That(unchanged!.Quantity, Is.EqualTo(50));
    }

    [Test]
    public async Task GetAllDrugs_FiltersOutExpiredAndLowOrEqualMinimumStock_AndRemovesAvailableOnlyParameter()
    {
        var getAllMethod = typeof(DrugsController).GetMethod(nameof(DrugsController.GetAllDrugs));
        Assert.That(getAllMethod, Is.Not.Null);
        Assert.That(getAllMethod!.GetParameters(), Is.Empty);

        using var context = CreateDbContext();
        var drugRepo = new DrugRepository(context);
        var drugService = new DrugService(drugRepo, NullLogger<DrugService>.Instance);
        var controller = new DrugsController(drugService);

        var futureDate = DateTime.Today.AddMonths(6);
        var todayDate = DateTime.Today;
        var pastDate = DateTime.Today.AddDays(-1);

        context.Drugs.AddRange(
            new Drug { DrugName = "Paracetamol", Price = 10m, Quantity = 100, MinimumStockQuantity = 10, ExpiryDate = futureDate, IsAvailable = true },
            new Drug { DrugName = "Crocin", Price = 10m, Quantity = 15, MinimumStockQuantity = 10, ExpiryDate = todayDate, IsAvailable = true },
            new Drug { DrugName = "Dolo", Price = 10m, Quantity = 10, MinimumStockQuantity = 10, ExpiryDate = futureDate, IsAvailable = true },
            new Drug { DrugName = "Ibuprofen", Price = 10m, Quantity = 5, MinimumStockQuantity = 10, ExpiryDate = futureDate, IsAvailable = true },
            new Drug { DrugName = "Cetirizine", Price = 10m, Quantity = 0, MinimumStockQuantity = 10, ExpiryDate = futureDate, IsAvailable = false },
            new Drug { DrugName = "Aspirin", Price = 10m, Quantity = 100, MinimumStockQuantity = 10, ExpiryDate = pastDate, IsAvailable = false }
        );
        await context.SaveChangesAsync();

        var actionResult = await controller.GetAllDrugs() as OkObjectResult;
        Assert.That(actionResult, Is.Not.Null);
        var response = actionResult!.Value as IEnumerable<DrugDto>;
        Assert.That(response, Is.Not.Null);

        var returnedNames = response!.Select(d => d.DrugName).ToList();
        Assert.That(returnedNames, Is.EquivalentTo(new[] { "Paracetamol", "Crocin" }));

        // Low-stock monitoring endpoint remains independent
        var lowStockResult = await controller.GetLowStockDrugs() as OkObjectResult;
        Assert.That(lowStockResult, Is.Not.Null);
        var lowStockResponse = lowStockResult!.Value as IEnumerable<DrugDto>;
        var lowStockNames = lowStockResponse!.Select(d => d.DrugName).ToList();
        Assert.That(lowStockNames, Is.EquivalentTo(new[] { "Dolo", "Ibuprofen", "Cetirizine" }));
    }

    [Test]
    public async Task CreateAndUpdateDrug_EnforcesQuantityMinimumStockExpiryAndManufacturingDateValidations()
    {
        using var context = CreateDbContext();
        var drugRepo = new DrugRepository(context);
        var drugService = new DrugService(drugRepo, NullLogger<DrugService>.Instance);
        var today = DateTime.UtcNow.Date;

        // Valid creation (ManufacturingDate == today, ExpiryDate == today + 30 days, MinimumStockQuantity == 5, Quantity == 6)
        var validCreate = await drugService.CreateDrugAsync(new CreateDrugDto
        {
            DrugName = "ValidDrug",
            Price = 10m,
            ManufacturingDate = today,
            ExpiryDate = today.AddDays(30),
            Quantity = 6,
            MinimumStockQuantity = 5,
            IsAvailable = true
        });
        Assert.That(validCreate.Data, Is.Not.Null);
        Assert.That(validCreate.Data!.ManufacturingDate.Date, Is.EqualTo(today));

        // Quantity == MinimumStockQuantity -> Invalid
        var equalQty = await drugService.CreateDrugAsync(new CreateDrugDto
        {
            DrugName = "EqualQty",
            Price = 10m,
            ManufacturingDate = today.AddDays(-10),
            ExpiryDate = today.AddDays(60),
            Quantity = 20,
            MinimumStockQuantity = 20
        });
        Assert.That(equalQty.Data, Is.Null);

        // Quantity < MinimumStockQuantity -> Invalid
        var lessQty = await drugService.CreateDrugAsync(new CreateDrugDto
        {
            DrugName = "LessQty",
            Price = 10m,
            ManufacturingDate = today.AddDays(-10),
            ExpiryDate = today.AddDays(60),
            Quantity = 10,
            MinimumStockQuantity = 20
        });
        Assert.That(lessQty.Data, Is.Null);

        // Quantity == 0 -> Invalid
        var zeroQty = await drugService.CreateDrugAsync(new CreateDrugDto
        {
            DrugName = "ZeroQty",
            Price = 10m,
            ManufacturingDate = today.AddDays(-10),
            ExpiryDate = today.AddDays(60),
            Quantity = 0,
            MinimumStockQuantity = 5
        });
        Assert.That(zeroQty.Data, Is.Null);

        // MinimumStockQuantity < 5 -> Invalid
        var lowMin = await drugService.CreateDrugAsync(new CreateDrugDto
        {
            DrugName = "LowMin",
            Price = 10m,
            ManufacturingDate = today.AddDays(-10),
            ExpiryDate = today.AddDays(60),
            Quantity = 10,
            MinimumStockQuantity = 4
        });
        Assert.That(lowMin.Data, Is.Null);

        // ExpiryDate < today + 30 days -> Invalid
        var nearExpiry = await drugService.CreateDrugAsync(new CreateDrugDto
        {
            DrugName = "NearExpiry",
            Price = 10m,
            ManufacturingDate = today.AddDays(-10),
            ExpiryDate = today.AddDays(29),
            Quantity = 50,
            MinimumStockQuantity = 10
        });
        Assert.That(nearExpiry.Data, Is.Null);

        // ManufacturingDate in the future -> Invalid
        var futureMfg = await drugService.CreateDrugAsync(new CreateDrugDto
        {
            DrugName = "FutureMfg",
            Price = 10m,
            ManufacturingDate = today.AddDays(1),
            ExpiryDate = today.AddDays(60),
            Quantity = 50,
            MinimumStockQuantity = 10
        });
        Assert.That(futureMfg.Data, Is.Null);

        // ManufacturingDate >= ExpiryDate -> Invalid
        var mfgAfterExp = await drugService.CreateDrugAsync(new CreateDrugDto
        {
            DrugName = "MfgAfterExp",
            Price = 10m,
            ManufacturingDate = today.AddDays(40),
            ExpiryDate = today.AddDays(30),
            Quantity = 50,
            MinimumStockQuantity = 10
        });
        Assert.That(mfgAfterExp.Data, Is.Null);

        // Update drug with invalid values -> Invalid
        var invalidUpdate = await drugService.UpdateDrugAsync(validCreate.Data.DrugId, new UpdateDrugDto
        {
            DrugName = "ValidDrug",
            Price = 10m,
            ManufacturingDate = today.AddDays(1),
            ExpiryDate = today.AddDays(10),
            Quantity = 5,
            MinimumStockQuantity = 5,
            IsAvailable = true
        });
        Assert.That(invalidUpdate.Data, Is.Null);
    }

    [Test]
    public async Task CreateSupplier_ValidatesPhoneNumber()
    {
        using var context = CreateDbContext();
        var supRepo = new SupplierRepository(context);
        var supService = new SupplierService(supRepo);

        var invalid9 = await supService.CreateSupplierAsync(new CreateSupplierDto
        {
            SupplierName = "Sup",
            Email = "sup@pharmacy.com",
            PhoneNumber = "123456789",
            Address = "100 Main St"
        });
        Assert.That(invalid9.Data, Is.Null);

        var invalid15 = await supService.CreateSupplierAsync(new CreateSupplierDto
        {
            SupplierName = "Sup",
            Email = "sup@pharmacy.com",
            PhoneNumber = "123456789012345",
            Address = "100 Main St"
        });
        Assert.That(invalid15.Data, Is.Null);

        var validTrimmed = await supService.CreateSupplierAsync(new CreateSupplierDto
        {
            SupplierName = "Sup",
            Email = "sup@pharmacy.com",
            PhoneNumber = "  +1234567890  ",
            Address = "100 Main St"
        });
        Assert.That(validTrimmed.Data, Is.Not.Null);
        Assert.That(validTrimmed.Data!.PhoneNumber, Is.EqualTo("+1234567890"));
    }

    [Test]
    public async Task DeductStock_UsesLatestPurchasePriceFromInventories_AndUpdatesDrugQuantity()
    {
        using var context = CreateDbContext();
        var invRepo = new InventoryRepository(context);
        var drugRepo = new DrugRepository(context);
        var supRepo = new SupplierRepository(context);
        var invService = new InventoryServiceClass(invRepo, drugRepo, supRepo, NullLogger<InventoryServiceClass>.Instance);
        var drugService = new DrugService(drugRepo, NullLogger<DrugService>.Instance);

        var supplier = await supRepo.AddAsync(new Supplier
        {
            SupplierName = "Apex",
            Email = "apex@pharmacy.com",
            PhoneNumber = "1234567890",
            Address = "100 Main St"
        });
        var drug = await drugRepo.AddAsync(new Drug
        {
            DrugName = "Amoxicillin",
            Price = 10m,
            ManufacturingDate = DateTime.UtcNow.AddMonths(-2),
            ExpiryDate = DateTime.UtcNow.AddYears(1),
            Quantity = 0,
            MinimumStockQuantity = 5,
            IsAvailable = false
        });

        await invService.AddInventoryStockAsync(new CreateInventoryStockDto
        {
            SupplierId = supplier.SupplierId,
            DrugId = drug.DrugId,
            PurchasePrice = 5m,
            QuantitySupplied = 100,
            SupplyDate = DateTime.UtcNow.AddDays(-2)
        });
        await invService.AddInventoryStockAsync(new CreateInventoryStockDto
        {
            SupplierId = supplier.SupplierId,
            DrugId = drug.DrugId,
            PurchasePrice = 7m,
            QuantitySupplied = 100,
            SupplyDate = DateTime.UtcNow.AddDays(-1)
        });

        var result = await drugService.DeductStockAsync(new DeductStockRequestDto
        {
            OrderId = 501,
            Items = new List<DeductStockItemDto> { new() { DrugId = drug.DrugId, Quantity = 120 } }
        });

        Assert.That(result.Data, Is.Not.Null);
        Assert.That(result.Data!.DrugCosts.Single().UnitCost, Is.EqualTo(7m));
        Assert.That(result.Data.DrugCosts.Single().TotalCost, Is.EqualTo(840m)); // 120 * 7 (latest purchase price)
        Assert.That(result.Data.DrugCosts.Single().HasUnknownCost, Is.False);
        Assert.That((await drugRepo.GetByIdAsync(drug.DrugId))!.Quantity, Is.EqualTo(80));
    }

    [Test]
    public async Task DeductAndRestore_UpdatesDrugQuantityAccurately()
    {
        using var context = CreateDbContext();
        var invRepo = new InventoryRepository(context);
        var drugRepo = new DrugRepository(context);
        var supRepo = new SupplierRepository(context);
        var invService = new InventoryServiceClass(invRepo, drugRepo, supRepo, NullLogger<InventoryServiceClass>.Instance);
        var drugService = new DrugService(drugRepo, NullLogger<DrugService>.Instance);

        var supplier = await supRepo.AddAsync(new Supplier
        {
            SupplierName = "Apex",
            Email = "apex@pharmacy.com",
            PhoneNumber = "1234567890",
            Address = "100 Main St"
        });
        var drug = await drugRepo.AddAsync(new Drug
        {
            DrugName = "Paracetamol",
            Price = 10m,
            ManufacturingDate = DateTime.UtcNow.AddMonths(-2),
            ExpiryDate = DateTime.UtcNow.AddYears(1),
            Quantity = 0,
            MinimumStockQuantity = 5,
            IsAvailable = false
        });

        await invService.AddInventoryStockAsync(new CreateInventoryStockDto
        {
            SupplierId = supplier.SupplierId,
            DrugId = drug.DrugId,
            PurchasePrice = 4m,
            QuantitySupplied = 10,
            SupplyDate = DateTime.UtcNow.AddDays(-10)
        });
        await invService.AddInventoryStockAsync(new CreateInventoryStockDto
        {
            SupplierId = supplier.SupplierId,
            DrugId = drug.DrugId,
            PurchasePrice = 6m,
            QuantitySupplied = 10,
            SupplyDate = DateTime.UtcNow.AddDays(-5)
        });

        var req = new DeductStockRequestDto
        {
            OrderId = 777,
            Items = new List<DeductStockItemDto> { new() { DrugId = drug.DrugId, Quantity = 15 } }
        };

        var deduct = await drugService.DeductStockAsync(req);
        Assert.That(deduct.Data, Is.Not.Null);
        Assert.That((await drugRepo.GetByIdAsync(drug.DrugId))!.Quantity, Is.EqualTo(5));

        var restore = await drugService.RestoreStockAsync(req);
        Assert.That(restore.Success, Is.True);
        Assert.That((await drugRepo.GetByIdAsync(drug.DrugId))!.Quantity, Is.EqualTo(20));
    }

    [Test]
    public async Task DeductStock_MultiDrugFailure_RollsBackAllStockChanges_AndHandlesOpeningStockUnknownCost()
    {
        using var context = CreateDbContext();
        var drugRepo = new DrugRepository(context);
        var drugService = new DrugService(drugRepo, NullLogger<DrugService>.Instance);

        var create1 = await drugService.CreateDrugAsync(new CreateDrugDto
        {
            DrugName = "OpeningDrug",
            Price = 10m,
            ManufacturingDate = DateTime.UtcNow.Date.AddDays(-10),
            ExpiryDate = DateTime.UtcNow.Date.AddDays(60),
            Quantity = 20,
            MinimumStockQuantity = 5,
            IsAvailable = true
        });
        var drug2 = await drugRepo.AddAsync(new Drug
        {
            DrugName = "ShortDrug",
            Price = 10m,
            ManufacturingDate = DateTime.UtcNow.AddDays(-10),
            ExpiryDate = DateTime.UtcNow.AddDays(60),
            Quantity = 2,
            MinimumStockQuantity = 5,
            IsAvailable = true
        });

        // Multi-drug deduction where drug2 fails -> drug1 must not be deducted
        var failed = await drugService.DeductStockAsync(new DeductStockRequestDto
        {
            OrderId = 888,
            Items = new List<DeductStockItemDto>
            {
                new() { DrugId = create1.Data!.DrugId, Quantity = 5 },
                new() { DrugId = drug2.DrugId, Quantity = 10 }
            }
        });
        Assert.That(failed.Data, Is.Null);
        Assert.That((await drugRepo.GetByIdAsync(create1.Data.DrugId))!.Quantity, Is.EqualTo(20));

        // Opening stock deduction marks HasUnknownCost = true and TotalCost = null
        var ok = await drugService.DeductStockAsync(new DeductStockRequestDto
        {
            OrderId = 889,
            Items = new List<DeductStockItemDto> { new() { DrugId = create1.Data.DrugId, Quantity = 5 } }
        });
        Assert.That(ok.Data, Is.Not.Null);
        Assert.That(ok.Data!.DrugCosts.Single().HasUnknownCost, Is.True);
        Assert.That(ok.Data.DrugCosts.Single().TotalCost, Is.Null);
    }
}

[TestFixture]
[Category("Integration")]
public class SqlServerConcurrencyTests
{
    private static string BuildTestConnectionString(string dbName) =>
        $"Server=(localdb)\\MSSQLLocalDB;Database={dbName};Trusted_Connection=True;MultipleActiveResultSets=True;TrustServerCertificate=True;Encrypt=True;Connection Timeout=5";

    private static InventoryDbContext CreateSqlContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new InventoryDbContext(options);
    }

    [Test]
    public async Task ConcurrentStockDeduction_AndConcurrentInwardStock_AreAtomicOnSqlServer()
    {
        var dbName = $"PMS_ConcurrencyTest_{Guid.NewGuid():N}";
        var connStr = BuildTestConnectionString(dbName);

        try
        {
            using (var setupCtx = CreateSqlContext(connStr))
            {
                await setupCtx.Database.MigrateAsync();

                var supplier = new Supplier
                {
                    SupplierName = "ConcurrencySup",
                    Email = "sup@pharmacy.com",
                    PhoneNumber = "1234567890",
                    Address = "100 Main St"
                };
                setupCtx.Suppliers.Add(supplier);
                var drug = new Drug
                {
                    DrugName = "ConcurrentDrug",
                    Price = 15m,
                    ManufacturingDate = DateTime.UtcNow.Date.AddDays(-10),
                    ExpiryDate = DateTime.UtcNow.Date.AddDays(90),
                    Quantity = 10,
                    MinimumStockQuantity = 5,
                    IsAvailable = true
                };
                setupCtx.Drugs.Add(drug);
                await setupCtx.SaveChangesAsync();

                // 1. Two simultaneous requests each deduct 7 units when available stock is 10
                async Task<bool> RunDeductAsync(int orderId)
                {
                    using var ctx = CreateSqlContext(connStr);
                    var svc = new DrugService(new DrugRepository(ctx), NullLogger<DrugService>.Instance);
                    var res = await svc.DeductStockAsync(new DeductStockRequestDto
                    {
                        OrderId = orderId,
                        Items = new List<DeductStockItemDto> { new() { DrugId = drug.DrugId, Quantity = 7 } }
                    });
                    return res.Data != null;
                }

                var deductResults = await Task.WhenAll(RunDeductAsync(1001), RunDeductAsync(1002));
                Assert.That(deductResults.Count(x => x), Is.EqualTo(1));
                Assert.That(deductResults.Count(x => !x), Is.EqualTo(1));

                using (var checkCtx = CreateSqlContext(connStr))
                {
                    var dbDrug = await checkCtx.Drugs.SingleAsync(d => d.DrugId == drug.DrugId);
                    Assert.That(dbDrug.Quantity, Is.EqualTo(3));
                }

                // 2. Two simultaneous inward stock requests (+25 and +35) must not overwrite each other
                async Task<bool> RunInwardAsync(int qty)
                {
                    using var ctx = CreateSqlContext(connStr);
                    var svc = new InventoryServiceClass(
                        new InventoryRepository(ctx),
                        new DrugRepository(ctx),
                        new SupplierRepository(ctx),
                        NullLogger<InventoryServiceClass>.Instance);
                    var res = await svc.AddInventoryStockAsync(new CreateInventoryStockDto
                    {
                        SupplierId = supplier.SupplierId,
                        DrugId = drug.DrugId,
                        PurchasePrice = 9m,
                        QuantitySupplied = qty
                    });
                    return res.Data != null;
                }

                var inwardResults = await Task.WhenAll(RunInwardAsync(25), RunInwardAsync(35));
                Assert.That(inwardResults.All(x => x), Is.True);

                using (var checkCtx = CreateSqlContext(connStr))
                {
                    var dbDrug = await checkCtx.Drugs.SingleAsync(d => d.DrugId == drug.DrugId);
                    Assert.That(dbDrug.Quantity, Is.EqualTo(63)); // 3 + 25 + 35
                }
            }
        }
        catch (Exception ex) when (ex.Message.Contains("LocalDB", StringComparison.OrdinalIgnoreCase) ||
                                   ex.Message.Contains("network-related", StringComparison.OrdinalIgnoreCase) ||
                                   ex.InnerException?.Message.Contains("LocalDB", StringComparison.OrdinalIgnoreCase) == true)
        {
            Assert.Ignore($"SQL Server LocalDB is not available in this environment: {ex.Message}");
        }
        finally
        {
            try
            {
                using var cleanupCtx = CreateSqlContext(connStr);
                await cleanupCtx.Database.EnsureDeletedAsync();
            }
            catch
            {
                // Best-effort cleanup
            }
        }
    }

    private static AuthorizationFilterContext CreateAuthFilterContext(
        string configuredInternalKey,
        string? providedInternalKey = null,
        string? jwtRole = null)
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [InternalServiceConstants.SecretKeyConfig] = configuredInternalKey
            })
            .Build();
        services.AddSingleton<IConfiguration>(config);

        var httpContext = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider()
        };

        if (providedInternalKey != null)
        {
            httpContext.Request.Headers[InternalServiceConstants.HeaderName] = providedInternalKey;
        }

        if (!string.IsNullOrEmpty(jwtRole))
        {
            var identity = new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.Role, jwtRole) },
                "TestJwt");
            httpContext.User = new ClaimsPrincipal(identity);
        }

        var actionContext = new ActionContext(
            httpContext,
            new RouteData(),
            new ActionDescriptor());

        return new AuthorizationFilterContext(actionContext, new List<IFilterMetadata>());
    }

    [Test]
    public void DrugsController_DeductAndRestoreStock_UseInternalOnlyAuth_AndAreHiddenFromSwagger()
    {
        var deductMethod = typeof(DrugsController).GetMethod(nameof(DrugsController.DeductStock))!;
        var restoreMethod = typeof(DrugsController).GetMethod(nameof(DrugsController.RestoreStock))!;
        var getAllMethod = typeof(DrugsController).GetMethod(nameof(DrugsController.GetAllDrugs))!;

        foreach (var method in new[] { deductMethod, restoreMethod })
        {
            Assert.That(method.GetCustomAttribute<InternalOnlyAuthorizeAttribute>(), Is.Not.Null, method.Name);
            Assert.That(method.GetCustomAttribute<InternalOrAdminAuthorizeAttribute>(), Is.Null, method.Name);

            var explorerAttr = method.GetCustomAttribute<ApiExplorerSettingsAttribute>();
            Assert.That(explorerAttr, Is.Not.Null, method.Name);
            Assert.That(explorerAttr!.IgnoreApi, Is.True, method.Name);
        }

        // Other DrugsController endpoints remain visible in Swagger
        var getAllExplorer = getAllMethod.GetCustomAttribute<ApiExplorerSettingsAttribute>();
        Assert.That(getAllExplorer?.IgnoreApi ?? false, Is.False);
        Assert.That(typeof(DrugsController).GetCustomAttribute<ApiExplorerSettingsAttribute>()?.IgnoreApi ?? false, Is.False);
    }

    [Test]
    public async Task InternalOnlyAuthorizeAttribute_RejectsAdminAndDoctorJwt_AllowsValidInternalKey()
    {
        var filter = new InternalOnlyAuthorizeAttribute();
        const string secret = "super-secret-internal-key";

        // Admin JWT -> 403 Forbidden
        var adminCtx = CreateAuthFilterContext(secret, jwtRole: UserRoles.Admin);
        await filter.OnAuthorizationAsync(adminCtx);
        Assert.That((adminCtx.Result as ObjectResult)?.StatusCode, Is.EqualTo(StatusCodes.Status403Forbidden));

        // Doctor JWT -> 403 Forbidden
        var doctorCtx = CreateAuthFilterContext(secret, jwtRole: UserRoles.Doctor);
        await filter.OnAuthorizationAsync(doctorCtx);
        Assert.That((doctorCtx.Result as ObjectResult)?.StatusCode, Is.EqualTo(StatusCodes.Status403Forbidden));

        // No JWT and no internal key -> 401 Unauthorized
        var anonCtx = CreateAuthFilterContext(secret);
        await filter.OnAuthorizationAsync(anonCtx);
        Assert.That((anonCtx.Result as ObjectResult)?.StatusCode, Is.EqualTo(StatusCodes.Status401Unauthorized));

        // Valid X-Internal-Service-Key -> Authorized (Result remains null)
        var internalCtx = CreateAuthFilterContext(secret, providedInternalKey: secret);
        await filter.OnAuthorizationAsync(internalCtx);
        Assert.That(internalCtx.Result, Is.Null);
    }
}
