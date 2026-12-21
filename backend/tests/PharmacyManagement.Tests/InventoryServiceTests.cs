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
            PhoneNumber = "  9876543210  ",
            Address = "100 Main St"
        });
        Assert.That(validTrimmed.Data, Is.Not.Null);
        Assert.That(validTrimmed.Data!.PhoneNumber, Is.EqualTo("9876543210"));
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
}
