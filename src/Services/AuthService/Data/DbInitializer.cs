using AuthService.Models;
using AuthService.Security;
using Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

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

        // 2. Pre-seed default development credentials independently (Admin and Doctor)
        var usersToSeed = new List<User>();

        if (!await context.Users.AnyAsync(u => u.Email.ToLower() == "admin@pharmacy.com"))
        {
            usersToSeed.Add(new User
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

        if (!await context.Users.AnyAsync(u => u.Email.ToLower() == "doctor@pharmacy.com"))
        {
            usersToSeed.Add(new User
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

        if (usersToSeed.Count > 0)
        {
            logger.LogInformation("Seeding {Count} default user(s)...", usersToSeed.Count);
            context.Users.AddRange(usersToSeed);
            await context.SaveChangesAsync();
            logger.LogInformation("Default users seeded successfully.");
        }
        else
        {
            logger.LogInformation("Default Admin and Doctor users already exist. Skipping seed data.");
        }
    }
}
