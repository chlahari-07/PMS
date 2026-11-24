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

        logger.LogInformation("Checking and seeding Suppliers, Drugs, and Inventories independently...");

        // 1. Seed Suppliers independently
        var seedSuppliers = new List<Supplier>
        {
            new()
            {
                SupplierName = "Apex Pharma Logistics",
                Email = "contact@apexpharma.com",
                PhoneNumber = "+1555123456",
                Address = "100 Medical Boulevard, Suite 400, Chicago, IL"
            },
            new()
            {
                SupplierName = "BioCare Health Supplies",
                Email = "sales@biocare.com",
                PhoneNumber = "+1555987654",
                Address = "742 Healthcare Parkway, Boston, MA"
            }
        };

        var existingSupplierEmails = await context.Suppliers
            .Select(s => s.Email.ToLower())
            .ToListAsync();

        var suppliersToAdd = seedSuppliers
            .Where(s => !existingSupplierEmails.Contains(s.Email.ToLower()))
            .ToList();

        if (suppliersToAdd.Any())
        {
            context.Suppliers.AddRange(suppliersToAdd);
            await context.SaveChangesAsync();
            logger.LogInformation("Seeded {Count} missing supplier record(s).", suppliersToAdd.Count);
        }

        // 2. Seed Drugs independently
        var seedDrugs = new List<Drug>
        {
            new()
            {
                DrugName = "Paracetamol 500mg",
                Description = "Pain reliever and a fever reducer (Acetaminophen)",
                Category = "Analgesics",
                Price = 9.99m,
                ExpiryDate = DateTime.UtcNow.AddYears(2),
                Quantity = 200,
                MinimumStockQuantity = 20,
                IsAvailable = true
            },
            new()
            {
                DrugName = "Amoxicillin 250mg",
                Description = "Broad-spectrum penicillin antibiotic",
                Category = "Antibiotics",
                Price = 18.50m,
                ExpiryDate = DateTime.UtcNow.AddYears(1),
                Quantity = 150,
                MinimumStockQuantity = 25,
                IsAvailable = true
            },
            new()
            {
                DrugName = "Ibuprofen 400mg",
                Description = "Nonsteroidal anti-inflammatory drug (NSAID)",
                Category = "Analgesics",
                Price = 12.00m,
                ExpiryDate = DateTime.UtcNow.AddMonths(18),
                Quantity = 300,
                MinimumStockQuantity = 30,
                IsAvailable = true
            },
            new()
            {
                DrugName = "Metformin 500mg",
                Description = "Oral diabetes medicine for blood sugar control",
                Category = "Antidiabetic",
                Price = 15.75m,
                ExpiryDate = DateTime.UtcNow.AddYears(2),
                Quantity = 120,
                MinimumStockQuantity = 20,
                IsAvailable = true
            },
            new()
            {
                DrugName = "Azithromycin 500mg",
                Description = "Macrolide antibiotic for respiratory tract infections",
                Category = "Antibiotics",
                Price = 24.50m,
                ExpiryDate = DateTime.UtcNow.AddMonths(8),
                Quantity = 10, // Below minimum 20 - low stock trigger
                MinimumStockQuantity = 20,
                IsAvailable = true
            },
            new()
            {
                DrugName = "Expired Aspirin 100mg",
                Description = "Aspirin batch past expiry date for QA testing",
                Category = "Analgesics",
                Price = 5.00m,
                ExpiryDate = DateTime.UtcNow.AddMonths(-3), // Expired 3 months ago
                Quantity = 50,
                MinimumStockQuantity = 15,
                IsAvailable = false
            }
        };

        var existingDrugNames = await context.Drugs
            .Select(d => d.DrugName.ToLower())
            .ToListAsync();

        var drugsToAdd = seedDrugs
            .Where(d => !existingDrugNames.Contains(d.DrugName.ToLower()))
            .ToList();

        if (drugsToAdd.Any())
        {
            context.Drugs.AddRange(drugsToAdd);
            await context.SaveChangesAsync();
            logger.LogInformation("Seeded {Count} missing drug record(s).", drugsToAdd.Count);
        }

        // 3. Seed Inventory records independently (never assume hardcoded IDs)
        var supplier1 = await context.Suppliers.FirstOrDefaultAsync(s => s.Email.ToLower() == "contact@apexpharma.com");
        var supplier2 = await context.Suppliers.FirstOrDefaultAsync(s => s.Email.ToLower() == "sales@biocare.com");

        var drug1 = await context.Drugs.FirstOrDefaultAsync(d => d.DrugName.ToLower() == "paracetamol 500mg");
        var drug2 = await context.Drugs.FirstOrDefaultAsync(d => d.DrugName.ToLower() == "amoxicillin 250mg");
        var drug3 = await context.Drugs.FirstOrDefaultAsync(d => d.DrugName.ToLower() == "ibuprofen 400mg");

        var inventoriesToAdd = new List<Inventory>();

        if (supplier1 != null && drug1 != null &&
            !await context.Inventories.AnyAsync(i => i.SupplierId == supplier1.SupplierId && i.DrugId == drug1.DrugId))
        {
            inventoriesToAdd.Add(new Inventory
            {
                SupplierId = supplier1.SupplierId,
                DrugId = drug1.DrugId,
                PurchasePrice = 5.50m,
                QuantitySupplied = 200,
                SupplyDate = DateTime.UtcNow.AddDays(-30)
            });
        }

        if (supplier2 != null && drug2 != null &&
            !await context.Inventories.AnyAsync(i => i.SupplierId == supplier2.SupplierId && i.DrugId == drug2.DrugId))
        {
            inventoriesToAdd.Add(new Inventory
            {
                SupplierId = supplier2.SupplierId,
                DrugId = drug2.DrugId,
                PurchasePrice = 11.00m,
                QuantitySupplied = 150,
                SupplyDate = DateTime.UtcNow.AddDays(-20)
            });
        }

        if (supplier1 != null && drug3 != null &&
            !await context.Inventories.AnyAsync(i => i.SupplierId == supplier1.SupplierId && i.DrugId == drug3.DrugId))
        {
            inventoriesToAdd.Add(new Inventory
            {
                SupplierId = supplier1.SupplierId,
                DrugId = drug3.DrugId,
                PurchasePrice = 7.00m,
                QuantitySupplied = 300,
                SupplyDate = DateTime.UtcNow.AddDays(-15)
            });
        }

        if (inventoriesToAdd.Any())
        {
            context.Inventories.AddRange(inventoriesToAdd);
            await context.SaveChangesAsync();
            logger.LogInformation("Seeded {Count} inventory record(s) successfully.", inventoriesToAdd.Count);
        }
        else
        {
            logger.LogInformation("All seed inventory records already exist.");
        }
    }
}
