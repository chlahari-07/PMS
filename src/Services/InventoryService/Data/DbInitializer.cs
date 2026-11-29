using InventoryService.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InventoryService.Data;

public static class DbInitializer
{
    public static async Task InitializeAsync(
        InventoryDbContext context,
        ILogger logger,
        IHostEnvironment environment)
    {
        if (context.Database.IsRelational())
        {
            try
            {
                logger.LogInformation("Applying EF Core migrations to SQL Server for InventoryService (Pharmacy_InventoryDB)...");
                await context.Database.MigrateAsync();
                logger.LogInformation("EF Core migrations applied successfully for InventoryService.");
            }
            catch (Exception ex)
            {
                logger.LogCritical(ex, "FATAL: Database migration failed for InventoryService! Application startup aborted.");
                throw;
            }
        }
        else
        {
            await context.Database.EnsureCreatedAsync();
        }

        // 1. Seed Suppliers independently
        if (!await context.Suppliers.AnyAsync())
        {
            logger.LogInformation("Seeding initial suppliers...");

            var suppliers = new[]
            {
                new Supplier
                {
                    SupplierName = "Apex Pharma Logistics",
                    Email = "contact@apexpharma.com",
                    PhoneNumber = "+1555123456",
                    Address = "100 Medical Boulevard, Suite 400, Chicago, IL"
                },
                new Supplier
                {
                    SupplierName = "BioCare Health Supplies",
                    Email = "sales@biocare.com",
                    PhoneNumber = "+1555987654",
                    Address = "742 Healthcare Parkway, Boston, MA"
                }
            };

            context.Suppliers.AddRange(suppliers);
            await context.SaveChangesAsync();
            logger.LogInformation("Initial suppliers seeded successfully.");
        }
        else
        {
            logger.LogInformation("Suppliers already exist. Skipping supplier seeding.");
        }

        // 2. Seed Drugs independently
        if (!await context.Drugs.AnyAsync())
        {
            logger.LogInformation("Seeding initial drugs...");

            var drugs = new[]
            {
                new Drug
                {
                    DrugName = "Paracetamol 500mg",
                    Description = "Pain reliever and a fever reducer (Acetaminophen)",
                    Price = 9.99m,
                    ManufacturingDate = DateTime.UtcNow.AddMonths(-6),
                    ExpiryDate = DateTime.UtcNow.AddYears(2),
                    Quantity = 200,
                    MinimumStockQuantity = 20,
                    IsAvailable = true
                },
                new Drug
                {
                    DrugName = "Amoxicillin 250mg",
                    Description = "Broad-spectrum penicillin antibiotic",
                    Price = 18.50m,
                    ManufacturingDate = DateTime.UtcNow.AddMonths(-4),
                    ExpiryDate = DateTime.UtcNow.AddYears(1),
                    Quantity = 150,
                    MinimumStockQuantity = 25,
                    IsAvailable = true
                },
                new Drug
                {
                    DrugName = "Ibuprofen 400mg",
                    Description = "Nonsteroidal anti-inflammatory drug (NSAID)",
                    Price = 12.00m,
                    ManufacturingDate = DateTime.UtcNow.AddMonths(-5),
                    ExpiryDate = DateTime.UtcNow.AddMonths(18),
                    Quantity = 300,
                    MinimumStockQuantity = 30,
                    IsAvailable = true
                },
                new Drug
                {
                    DrugName = "Metformin 500mg",
                    Description = "Oral diabetes medicine for blood sugar control",
                    Price = 15.75m,
                    ManufacturingDate = DateTime.UtcNow.AddMonths(-3),
                    ExpiryDate = DateTime.UtcNow.AddYears(2),
                    Quantity = 120,
                    MinimumStockQuantity = 20,
                    IsAvailable = true
                },
                new Drug
                {
                    DrugName = "Azithromycin 500mg",
                    Description = "Macrolide antibiotic for respiratory tract infections",
                    Price = 24.50m,
                    ManufacturingDate = DateTime.UtcNow.AddMonths(-4),
                    ExpiryDate = DateTime.UtcNow.AddMonths(8),
                    Quantity = 10, // Below minimum 20 - low stock trigger
                    MinimumStockQuantity = 20,
                    IsAvailable = true
                },
                new Drug
                {
                    DrugName = "Expired Aspirin 100mg",
                    Description = "Aspirin batch past expiry date for QA testing",
                    Price = 5.00m,
                    ManufacturingDate = DateTime.UtcNow.AddMonths(-15),
                    ExpiryDate = DateTime.UtcNow.AddMonths(-3), // Expired 3 months ago
                    Quantity = 50,
                    MinimumStockQuantity = 15,
                    IsAvailable = false
                }
            };

            context.Drugs.AddRange(drugs);
            await context.SaveChangesAsync();
            logger.LogInformation("Initial drugs seeded successfully.");
        }
        else
        {
            logger.LogInformation("Inventory database already contains drug records. Skipping drug seeding.");
        }

        // 3. Seed Inventories independently using verified existing Supplier and Drug records
        if (!await context.Inventories.AnyAsync())
        {
            logger.LogInformation("Seeding initial inventory records...");

            var apexSupplier = await context.Suppliers.FirstOrDefaultAsync(s => s.Email == "contact@apexpharma.com")
                               ?? await context.Suppliers.OrderBy(s => s.SupplierId).FirstOrDefaultAsync();
            var bioCareSupplier = await context.Suppliers.FirstOrDefaultAsync(s => s.Email == "sales@biocare.com")
                                  ?? apexSupplier;

            var paracetamol = await context.Drugs.FirstOrDefaultAsync(d => d.DrugName == "Paracetamol 500mg");
            var amoxicillin = await context.Drugs.FirstOrDefaultAsync(d => d.DrugName == "Amoxicillin 250mg");
            var ibuprofen = await context.Drugs.FirstOrDefaultAsync(d => d.DrugName == "Ibuprofen 400mg");

            var inventorySeedList = new List<Inventory>();

            if (apexSupplier != null && paracetamol != null)
            {
                inventorySeedList.Add(new Inventory
                {
                    SupplierId = apexSupplier.SupplierId,
                    DrugId = paracetamol.DrugId,
                    PurchasePrice = 5.50m,
                    QuantitySupplied = 200,
                    SupplyDate = DateTime.UtcNow.AddDays(-30)
                });
            }

            if (bioCareSupplier != null && amoxicillin != null)
            {
                inventorySeedList.Add(new Inventory
                {
                    SupplierId = bioCareSupplier.SupplierId,
                    DrugId = amoxicillin.DrugId,
                    PurchasePrice = 11.00m,
                    QuantitySupplied = 150,
                    SupplyDate = DateTime.UtcNow.AddDays(-20)
                });
            }

            if (apexSupplier != null && ibuprofen != null)
            {
                inventorySeedList.Add(new Inventory
                {
                    SupplierId = apexSupplier.SupplierId,
                    DrugId = ibuprofen.DrugId,
                    PurchasePrice = 7.00m,
                    QuantitySupplied = 300,
                    SupplyDate = DateTime.UtcNow.AddDays(-15)
                });
            }

            if (inventorySeedList.Count > 0)
            {
                context.Inventories.AddRange(inventorySeedList);
                await context.SaveChangesAsync();
                logger.LogInformation("Inventory records seeded successfully ({Count} records).", inventorySeedList.Count);
            }
            else
            {
                logger.LogWarning("Skipped inventory seeding because matching supplier or drug records were not found.");
            }
        }
        else
        {
            logger.LogInformation("Inventory records already exist. Skipping inventory seeding.");
        }

        // 4. Reconcile StockBatches if empty (for InMemory or newly seeded DBs)
        if (!await context.StockBatches.AnyAsync())
        {
            var drugs = await context.Drugs.ToListAsync();
            var inventoriesByDrug = (await context.Inventories
                .OrderBy(i => i.SupplyDate)
                .ThenBy(i => i.InventoryId)
                .ToListAsync())
                .GroupBy(i => i.DrugId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var batchesToSeed = new List<StockBatch>();
            foreach (var drug in drugs)
            {
                if (inventoriesByDrug.TryGetValue(drug.DrugId, out var drugInventories) &&
                    drugInventories.Sum(i => i.QuantitySupplied) == drug.Quantity)
                {
                    foreach (var inv in drugInventories)
                    {
                        batchesToSeed.Add(new StockBatch
                        {
                            DrugId = inv.DrugId,
                            InventoryId = inv.InventoryId,
                            PurchasePrice = inv.PurchasePrice,
                            InitialQuantity = inv.QuantitySupplied,
                            RemainingQuantity = inv.QuantitySupplied,
                            SupplyDate = inv.SupplyDate,
                            IsOpeningStock = false
                        });
                    }
                }
                else if (drug.Quantity > 0)
                {
                    batchesToSeed.Add(new StockBatch
                    {
                        DrugId = drug.DrugId,
                        InventoryId = null,
                        PurchasePrice = null,
                        InitialQuantity = drug.Quantity,
                        RemainingQuantity = drug.Quantity,
                        SupplyDate = drug.CreatedDate,
                        IsOpeningStock = true
                    });
                }
            }

            if (batchesToSeed.Count > 0)
            {
                context.StockBatches.AddRange(batchesToSeed);
                await context.SaveChangesAsync();
                logger.LogInformation("StockBatch records initialized ({Count} batches).", batchesToSeed.Count);
            }
        }
    }
}
