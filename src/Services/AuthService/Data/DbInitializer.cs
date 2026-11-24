using AuthService.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PharmacyManagement.Common.Models;
using PharmacyManagement.Common.Security;

namespace AuthService.Data;

public static class DbInitializer
{
    public static async Task InitializeAsync(
        AuthDbContext context,
        ILogger logger,
        IHostEnvironment environment)
    {
        // 1. Relational database migration: execute EF Core migrations
        if (context.Database.IsRelational())
        {
            try
            {
                logger.LogInformation("Applying EF Core migrations to SQL Server for AuthService (Pharmacy_UserDB)...");
                await context.Database.MigrateAsync();
                logger.LogInformation("EF Core migrations applied successfully for AuthService.");
            }
            catch (Exception ex)
            {
                logger.LogCritical(ex, "FATAL: Database migration failed for AuthService! Application startup aborted.");
                // Strictly re-throw to stop application startup. Never fall back to EnsureCreatedAsync on SQL Server.
                throw;
            }
        }
        else
        {
            // InMemory testing database only
            await context.Database.EnsureCreatedAsync();
        }

        // 2. Independently ensure default Admin and Doctor seed records exist
        logger.LogInformation("Checking and seeding initial Admin and Doctor credentials independently...");

        var usersToAdd = new List<User>();

        bool adminExists = await context.Users.AnyAsync(u => u.Email.ToLower() == "admin@pharmacy.com");
        if (!adminExists)
        {
            usersToAdd.Add(new User
            {
                Name = "System Administrator",
                Email = "admin@pharmacy.com",
                PhoneNumber = "+1234567890",
                PasswordHash = PasswordHasher.HashPassword("Admin@123"),
                Role = UserRoles.Admin,
                IsActive = true,
                CreatedDate = DateTime.UtcNow
            });
        }

        bool doctorExists = await context.Users.AnyAsync(u => u.Email.ToLower() == "doctor@pharmacy.com");
        if (!doctorExists)
        {
            usersToAdd.Add(new User
            {
                Name = "Dr. Robert Smith",
                Email = "doctor@pharmacy.com",
                PhoneNumber = "+1987654321",
                PasswordHash = PasswordHasher.HashPassword("Doctor@123"),
                Role = UserRoles.Doctor,
                IsActive = true,
                CreatedDate = DateTime.UtcNow
            });
        }

        if (usersToAdd.Any())
        {
            context.Users.AddRange(usersToAdd);
            await context.SaveChangesAsync();
            logger.LogInformation("Seeded {Count} missing default user(s) successfully.", usersToAdd.Count);
        }
        else
        {
            logger.LogInformation("Default Admin and Doctor seed users already exist.");
        }
    }
}
