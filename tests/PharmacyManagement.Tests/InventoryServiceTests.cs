using Common;
using InventoryService.Controllers;
using InventoryService.Data;
using InventoryService.DTOs;
using InventoryService.Models;
using InventoryService.Repositories;
using InventoryService.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
        var emptyResp = emptyAction!.Value as ApiResponse<IEnumerable<InventoryDto>>;
        Assert.That(emptyResp!.Success, Is.True);
        Assert.That(emptyResp.Data, Is.Empty);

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
        var populatedResp = populatedAction!.Value as ApiResponse<IEnumerable<InventoryDto>>;
        Assert.That(populatedResp!.Data!.Count(), Is.EqualTo(1));
        var item = populatedResp.Data!.First();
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
        var payload = createdResult.Value as ApiResponse<InventoryDto>;
        Assert.That(payload!.Success, Is.True);
        Assert.That(payload.Data!.SupplyDate, Is.GreaterThan(DateTime.UtcNow.AddMinutes(-5)));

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

        Assert.That(result.Success, Is.False);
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
        var response = actionResult!.Value as ApiResponse<IEnumerable<DrugDto>>;
        Assert.That(response, Is.Not.Null);
        Assert.That(response!.Success, Is.True);

        var returnedNames = response.Data!.Select(d => d.DrugName).ToList();
        Assert.That(returnedNames, Is.EquivalentTo(new[] { "Paracetamol", "Crocin" }));

        // Low-stock monitoring endpoint remains independent
        var lowStockResult = await controller.GetLowStockDrugs() as OkObjectResult;
        Assert.That(lowStockResult, Is.Not.Null);
        var lowStockResponse = lowStockResult!.Value as ApiResponse<IEnumerable<DrugDto>>;
        var lowStockNames = lowStockResponse!.Data!.Select(d => d.DrugName).ToList();
        Assert.That(lowStockNames, Is.EquivalentTo(new[] { "Dolo", "Ibuprofen", "Cetirizine" }));
    }
}
