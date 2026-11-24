using InventoryService.Data;
using InventoryService.DTOs;
using InventoryService.Models;
using InventoryService.Repositories;
using InventoryService.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using NUnit.Framework;

namespace InventoryService.Tests;

[TestFixture]
public class InventoryServiceTests
{
    private Mock<IInventoryRepository> _inventoryRepoMock = null!;
    private Mock<IDrugRepository> _drugRepoMock = null!;
    private Mock<ISupplierRepository> _supplierRepoMock = null!;
    private Mock<ILogger<InventoryServiceClass>> _inventoryLoggerMock = null!;
    private Mock<ILogger<DrugService>> _drugLoggerMock = null!;
    private InventoryServiceClass _inventoryService = null!;
    private DrugService _drugService = null!;

    [SetUp]
    public void SetUp()
    {
        _inventoryRepoMock = new Mock<IInventoryRepository>();
        _drugRepoMock = new Mock<IDrugRepository>();
        _supplierRepoMock = new Mock<ISupplierRepository>();
        _inventoryLoggerMock = new Mock<ILogger<InventoryServiceClass>>();
        _drugLoggerMock = new Mock<ILogger<DrugService>>();

        _inventoryService = new InventoryServiceClass(
            _inventoryRepoMock.Object,
            _drugRepoMock.Object,
            _supplierRepoMock.Object,
            _inventoryLoggerMock.Object);

        _drugService = new DrugService(_drugRepoMock.Object, _drugLoggerMock.Object);
    }

    [Test]
    public async Task GetAllInventoryAsync_WithRecords_MapsDtosCorrectly()
    {
        // Arrange
        var supplyDate = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);
        var records = new List<Inventory>
        {
            new()
            {
                InventoryId = 1,
                SupplierId = 10,
                Supplier = new Supplier { SupplierId = 10, SupplierName = "Apex Pharma" },
                DrugId = 20,
                Drug = new Drug { DrugId = 20, DrugName = "Paracetamol 500mg" },
                PurchasePrice = 5.50m,
                QuantitySupplied = 200,
                SupplyDate = supplyDate
            }
        };

        _inventoryRepoMock.Setup(r => r.GetAllWithDetailsAsync()).ReturnsAsync(records);

        // Act
        var result = await _inventoryService.GetAllInventoryAsync();

        // Assert
        Assert.That(result.Success, Is.True);
        var list = result.Data!.ToList();
        Assert.That(list, Has.Count.EqualTo(1));
        Assert.That(list[0].InventoryId, Is.EqualTo(1));
        Assert.That(list[0].SupplierId, Is.EqualTo(10));
        Assert.That(list[0].SupplierName, Is.EqualTo("Apex Pharma"));
        Assert.That(list[0].DrugId, Is.EqualTo(20));
        Assert.That(list[0].DrugName, Is.EqualTo("Paracetamol 500mg"));
        Assert.That(list[0].PurchasePrice, Is.EqualTo(5.50m));
        Assert.That(list[0].QuantitySupplied, Is.EqualTo(200));
        Assert.That(list[0].SupplyDate, Is.EqualTo(supplyDate));
    }

    [Test]
    public async Task GetAllInventoryAsync_WhenNoRecords_ReturnsEmptyCollection()
    {
        // Arrange
        _inventoryRepoMock.Setup(r => r.GetAllWithDetailsAsync()).ReturnsAsync(new List<Inventory>());

        // Act
        var result = await _inventoryService.GetAllInventoryAsync();

        // Assert
        Assert.That(result.Success, Is.True);
        Assert.That(result.Data, Is.Not.Null);
        Assert.That(result.Data!.Any(), Is.False);
    }

    [Test]
    public void GetAllInventoryAsync_WhenRepositoryFails_LogsAndRethrowsException()
    {
        // Arrange
        _inventoryRepoMock
            .Setup(r => r.GetAllWithDetailsAsync())
            .ThrowsAsync(new InvalidOperationException("SQL connection failed"));

        // Act & Assert
        Assert.ThrowsAsync<InvalidOperationException>(async () => await _inventoryService.GetAllInventoryAsync());
    }

    [Test]
    public async Task AddInventoryStockAsync_ValidInwardStock_UpdatesDrugStockAndSavesAtomically()
    {
        // Arrange
        var supplier = new Supplier { SupplierId = 1, SupplierName = "Apex Pharma" };
        var drug = new Drug
        {
            DrugId = 2,
            DrugName = "Amoxicillin 250mg",
            Quantity = 10,
            IsAvailable = false,
            ExpiryDate = DateTime.UtcNow.AddYears(1)
        };

        _supplierRepoMock.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(supplier);
        _drugRepoMock.Setup(r => r.GetByIdAsync(2)).ReturnsAsync(drug);
        _inventoryRepoMock
            .Setup(r => r.AddInwardStockAtomicAsync(It.IsAny<Inventory>(), It.IsAny<Drug>()))
            .ReturnsAsync((Inventory inv, Drug _) =>
            {
                inv.InventoryId = 99;
                return inv;
            });

        var dto = new CreateInventoryStockDto
        {
            SupplierId = 1,
            DrugId = 2,
            PurchasePrice = 11.25m,
            QuantitySupplied = 50
        };

        // Act
        var result = await _inventoryService.AddInventoryStockAsync(dto);

        // Assert
        Assert.That(result.Success, Is.True);
        Assert.That(result.Data, Is.Not.Null);
        Assert.That(result.Data!.InventoryId, Is.EqualTo(99));
        Assert.That(result.Data.SupplierName, Is.EqualTo("Apex Pharma"));
        Assert.That(result.Data.DrugName, Is.EqualTo("Amoxicillin 250mg"));
        Assert.That(result.Data.SupplyDate, Is.GreaterThan(DateTime.UtcNow.AddMinutes(-5)));
        Assert.That(drug.Quantity, Is.EqualTo(60));
        Assert.That(drug.IsAvailable, Is.True);
        _inventoryRepoMock.Verify(r => r.AddInwardStockAtomicAsync(It.IsAny<Inventory>(), drug), Times.Once);
    }

    [Test]
    public async Task AddInventoryStockAsync_MissingSupplier_ReturnsFailureWithoutSaving()
    {
        // Arrange
        _supplierRepoMock.Setup(r => r.GetByIdAsync(999)).ReturnsAsync((Supplier?)null);

        var dto = new CreateInventoryStockDto
        {
            SupplierId = 999,
            DrugId = 1,
            PurchasePrice = 5.00m,
            QuantitySupplied = 20
        };

        // Act
        var result = await _inventoryService.AddInventoryStockAsync(dto);

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("Supplier ID 999 not found"));
        _inventoryRepoMock.Verify(r => r.AddInwardStockAtomicAsync(It.IsAny<Inventory>(), It.IsAny<Drug>()), Times.Never);
    }

    [Test]
    public async Task AddInventoryStockAsync_MissingDrug_ReturnsFailureWithoutSaving()
    {
        // Arrange
        _supplierRepoMock.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new Supplier { SupplierId = 1, SupplierName = "Apex" });
        _drugRepoMock.Setup(r => r.GetByIdAsync(999)).ReturnsAsync((Drug?)null);

        var dto = new CreateInventoryStockDto
        {
            SupplierId = 1,
            DrugId = 999,
            PurchasePrice = 5.00m,
            QuantitySupplied = 20
        };

        // Act
        var result = await _inventoryService.AddInventoryStockAsync(dto);

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("Drug ID 999 not found"));
        _inventoryRepoMock.Verify(r => r.AddInwardStockAtomicAsync(It.IsAny<Inventory>(), It.IsAny<Drug>()), Times.Never);
    }

    [TestCase(0)]
    [TestCase(-10.5)]
    public async Task AddInventoryStockAsync_InvalidPurchasePrice_ReturnsFailure(decimal invalidPrice)
    {
        // Arrange
        var dto = new CreateInventoryStockDto
        {
            SupplierId = 1,
            DrugId = 1,
            PurchasePrice = invalidPrice,
            QuantitySupplied = 10
        };

        // Act
        var result = await _inventoryService.AddInventoryStockAsync(dto);

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("PurchasePrice"));
        _inventoryRepoMock.Verify(r => r.AddInwardStockAtomicAsync(It.IsAny<Inventory>(), It.IsAny<Drug>()), Times.Never);
    }

    [TestCase(0)]
    [TestCase(-5)]
    public async Task AddInventoryStockAsync_ZeroOrNegativeQuantity_ReturnsFailure(int invalidQty)
    {
        // Arrange
        var dto = new CreateInventoryStockDto
        {
            SupplierId = 1,
            DrugId = 1,
            PurchasePrice = 5.00m,
            QuantitySupplied = invalidQty
        };

        // Act
        var result = await _inventoryService.AddInventoryStockAsync(dto);

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("QuantitySupplied"));
        _inventoryRepoMock.Verify(r => r.AddInwardStockAtomicAsync(It.IsAny<Inventory>(), It.IsAny<Drug>()), Times.Never);
    }

    [Test]
    public void AddInventoryStockAsync_AtomicPersistenceThrows_DoesNotSwallowOrReturnSuccess()
    {
        // Arrange
        _supplierRepoMock.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new Supplier { SupplierId = 1, SupplierName = "Apex" });
        _drugRepoMock.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new Drug
        {
            DrugId = 1,
            DrugName = "Paracetamol",
            Quantity = 10,
            ExpiryDate = DateTime.UtcNow.AddYears(1)
        });
        _inventoryRepoMock
            .Setup(r => r.AddInwardStockAtomicAsync(It.IsAny<Inventory>(), It.IsAny<Drug>()))
            .ThrowsAsync(new DbUpdateException("Simulated transaction rollback"));

        var dto = new CreateInventoryStockDto
        {
            SupplierId = 1,
            DrugId = 1,
            PurchasePrice = 5.00m,
            QuantitySupplied = 10
        };

        // Act & Assert
        Assert.ThrowsAsync<DbUpdateException>(async () => await _inventoryService.AddInventoryStockAsync(dto));
    }

    [Test]
    public async Task DeductStockAsync_DuplicateDrugIdsExceedingStock_FailsAtomicallyWithoutPartialUpdate()
    {
        // Arrange
        var drug = new Drug
        {
            DrugId = 1,
            DrugName = "Paracetamol 500mg",
            Quantity = 5,
            IsAvailable = true,
            ExpiryDate = DateTime.UtcNow.AddYears(1)
        };
        _drugRepoMock.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(drug);

        var request = new DeductStockRequestDto
        {
            Items = new List<DeductStockItemDto>
            {
                new() { DrugId = 1, Quantity = 3 },
                new() { DrugId = 1, Quantity = 4 } // Total 7 > 5
            }
        };

        // Act
        var result = await _drugService.DeductStockAsync(request);

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(drug.Quantity, Is.EqualTo(5)); // Unchanged!
        _drugRepoMock.Verify(r => r.UpdateRangeAtomicAsync(It.IsAny<IEnumerable<Drug>>()), Times.Never);
    }

    [Test]
    public async Task RestoreStockAsync_MissingDrug_AbortsWithoutReportingSuccess()
    {
        // Arrange
        var drug1 = new Drug { DrugId = 1, DrugName = "Drug1", Quantity = 10, ExpiryDate = DateTime.UtcNow.AddYears(1) };
        _drugRepoMock.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(drug1);
        _drugRepoMock.Setup(r => r.GetByIdAsync(999)).ReturnsAsync((Drug?)null);

        var request = new DeductStockRequestDto
        {
            Items = new List<DeductStockItemDto>
            {
                new() { DrugId = 1, Quantity = 5 },
                new() { DrugId = 999, Quantity = 2 }
            }
        };

        // Act
        var result = await _drugService.RestoreStockAsync(request);

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("999"));
        _drugRepoMock.Verify(r => r.UpdateRangeAtomicAsync(It.IsAny<IEnumerable<Drug>>()), Times.Never);
    }

    [Test]
    public async Task DbInitializer_WhenDrugsAlreadyExist_StillSeedsSuppliersAndInventoriesWithoutDuplicates()
    {
        // Arrange
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseInMemoryDatabase($"InventorySeedTest_{Guid.NewGuid()}")
            .Options;

        await using var context = new InventoryDbContext(options);
        context.Drugs.Add(new Drug
        {
            DrugName = "Paracetamol 500mg",
            Price = 9.99m,
            ExpiryDate = DateTime.UtcNow.AddYears(1),
            Quantity = 200,
            IsAvailable = true
        });
        await context.SaveChangesAsync();

        var logger = Mock.Of<ILogger>();
        var env = Mock.Of<IHostEnvironment>();

        // Act
        await DbInitializer.InitializeAsync(context, logger, env);
        await DbInitializer.InitializeAsync(context, logger, env); // Idempotency check

        // Assert
        Assert.That(await context.Suppliers.CountAsync(), Is.EqualTo(2));
        Assert.That(await context.Drugs.CountAsync(), Is.EqualTo(6));
        Assert.That(await context.Inventories.CountAsync(), Is.EqualTo(3));
    }
}
