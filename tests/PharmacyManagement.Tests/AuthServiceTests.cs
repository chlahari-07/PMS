using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Reflection;
using System.Security.Claims;
using AuthService.Controllers;
using AuthService.Data;
using AuthService.DTOs;
using AuthService.Models;
using AuthService.Repositories;
using AuthService.Security;
using Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using AuthSvc = AuthService.Services.AuthService;

namespace PharmacyManagement.Tests;

[TestFixture]
public class AuthServiceTests
{
    private static AuthDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AuthDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AuthDbContext(options);
    }

    [Test]
    public async Task DbInitializer_SeedsAdminAndDoctorIndependently_AndIdempotently()
    {
        using var context = CreateDbContext();

        await DbInitializer.InitializeAsync(context, NullLogger.Instance, new TestHostEnvironment());
        Assert.That(await context.Users.CountAsync(), Is.EqualTo(2));

        await DbInitializer.InitializeAsync(context, NullLogger.Instance, new TestHostEnvironment());
        Assert.That(await context.Users.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task RegisterAndLogin_EnforcesUniqueEmail_AndAuthenticatesWithoutRoleSelection()
    {
        using var context = CreateDbContext();
        await DbInitializer.InitializeAsync(context, NullLogger.Instance, new TestHostEnvironment());
        var repo = new UserRepository(context);
        var jwtSettings = new JwtSettings
        {
            SecretKey = "TestJwtSecretKey_MustBeAtLeast32CharactersLong!",
            Issuer = "TestIssuer",
            Audience = "TestAudience",
            ExpiryMinutes = 60
        };
        var authService = new AuthSvc(repo, jwtSettings);

        var reg = await authService.RegisterAsync(new RegisterDto
        {
            Name = "Jane Doe",
            Email = "Jane.Doe@Gmail.com",
            PhoneNumber = "9876500001",
            Password = "Password@123"
        });
        Assert.That(reg.Data, Is.Not.Null);
        Assert.That(reg.Data!.Role, Is.EqualTo(UserRoles.Doctor));
        Assert.That(reg.Data.Token, Is.Not.Empty);

        // Duplicate email (case-insensitive)
        var dup = await authService.RegisterAsync(new RegisterDto
        {
            Name = "Jane",
            Email = "jane.doe@gmail.com",
            PhoneNumber = "9876500002",
            Password = "Password@123"
        });
        Assert.That(dup.Data, Is.Null);

        // Login as Doctor without specifying role
        var doctorLogin = await authService.LoginAsync(new LoginDto
        {
            Email = "jane.doe@gmail.com",
            Password = "Password@123"
        });
        Assert.That(doctorLogin.Data, Is.Not.Null);
        Assert.That(doctorLogin.Data!.Role, Is.EqualTo(UserRoles.Doctor));
        Assert.That(doctorLogin.Data.Token, Is.Not.Empty);

        var handler = new JwtSecurityTokenHandler();
        var doctorJwt = handler.ReadJwtToken(doctorLogin.Data.Token);
        var doctorRoleClaim = doctorJwt.Claims.FirstOrDefault(c => c.Type == ClaimTypes.Role || c.Type == "role")?.Value;
        Assert.That(doctorRoleClaim, Is.EqualTo(UserRoles.Doctor));

        // Login as Admin without specifying role
        var adminLogin = await authService.LoginAsync(new LoginDto
        {
            Email = "admin@pharmacy.com",
            Password = "Admin@123"
        });
        Assert.That(adminLogin.Data, Is.Not.Null);
        Assert.That(adminLogin.Data!.Role, Is.EqualTo(UserRoles.Admin));
        var adminJwt = handler.ReadJwtToken(adminLogin.Data.Token);
        var adminRoleClaim = adminJwt.Claims.FirstOrDefault(c => c.Type == ClaimTypes.Role || c.Type == "role")?.Value;
        Assert.That(adminRoleClaim, Is.EqualTo(UserRoles.Admin));

        // Invalid password
        var badPassword = await authService.LoginAsync(new LoginDto
        {
            Email = "admin@pharmacy.com",
            Password = "WrongPassword"
        });
        Assert.That(badPassword.Data, Is.Null);

        // Non-existing email
        var missingUser = await authService.LoginAsync(new LoginDto
        {
            Email = "nobody@pharmacy.com",
            Password = "Password@123"
        });
        Assert.That(missingUser.Data, Is.Null);
    }

    [Test]
    public void RegisterDto_ValidatesNameEmailDomainAndPhoneNumber()
    {
        static bool IsValid(RegisterDto dto) =>
            Validator.TryValidateObject(dto, new ValidationContext(dto), new List<ValidationResult>(), validateAllProperties: true);

        // Valid cases across all 5 permitted email domains, multi-word names, and Indian mobile numbers
        Assert.That(IsValid(new RegisterDto { Name = "Lahari", Email = "lahari@gmail.com", PhoneNumber = "9876543210", Password = "Password@123" }), Is.True);
        Assert.That(IsValid(new RegisterDto { Name = "Chikoti Lahari", Email = "doctor@OUTLOOK.COM", PhoneNumber = "8765432109", Password = "Password@123" }), Is.True);
        Assert.That(IsValid(new RegisterDto { Name = "Sai Kumar", Email = "admin@pharmacy.com", PhoneNumber = "7654321098", Password = "Password@123" }), Is.True);
        Assert.That(IsValid(new RegisterDto { Name = "Test User", Email = "user@yahoo.com", PhoneNumber = "6123456789", Password = "Password@123" }), Is.True);
        Assert.That(IsValid(new RegisterDto { Name = "Employee Name", Email = "employee@capgemini.com", PhoneNumber = "9123456789", Password = "Password@123" }), Is.True);

        // Invalid names
        Assert.That(IsValid(new RegisterDto { Name = "Lahari123", Email = "lahari@gmail.com", PhoneNumber = "9876543210", Password = "Password@123" }), Is.False);
        Assert.That(IsValid(new RegisterDto { Name = "Lahari@", Email = "lahari@gmail.com", PhoneNumber = "9876543210", Password = "Password@123" }), Is.False);
        Assert.That(IsValid(new RegisterDto { Name = "La", Email = "lahari@gmail.com", PhoneNumber = "9876543210", Password = "Password@123" }), Is.False);
        Assert.That(IsValid(new RegisterDto { Name = "Sai   Kumar", Email = "lahari@gmail.com", PhoneNumber = "9876543210", Password = "Password@123" }), Is.False);

        // Invalid email domains (including lookalike)
        Assert.That(IsValid(new RegisterDto { Name = "Lahari", Email = "user@hotmail.com", PhoneNumber = "9876543210", Password = "Password@123" }), Is.False);
        Assert.That(IsValid(new RegisterDto { Name = "Lahari", Email = "user@example.com", PhoneNumber = "9876543210", Password = "Password@123" }), Is.False);
        Assert.That(IsValid(new RegisterDto { Name = "Lahari", Email = "user@gmail.com.fake", PhoneNumber = "9876543210", Password = "Password@123" }), Is.False);

        // Invalid phone numbers (9 digits, 11 digits, starts with <6, country code, letters, special chars)
        Assert.That(IsValid(new RegisterDto { Name = "Lahari", Email = "lahari@gmail.com", PhoneNumber = "987654321", Password = "Password@123" }), Is.False);
        Assert.That(IsValid(new RegisterDto { Name = "Lahari", Email = "lahari@gmail.com", PhoneNumber = "98765432101", Password = "Password@123" }), Is.False);
        Assert.That(IsValid(new RegisterDto { Name = "Lahari", Email = "lahari@gmail.com", PhoneNumber = "5123456789", Password = "Password@123" }), Is.False);
        Assert.That(IsValid(new RegisterDto { Name = "Lahari", Email = "lahari@gmail.com", PhoneNumber = "+919876543210", Password = "Password@123" }), Is.False);
        Assert.That(IsValid(new RegisterDto { Name = "Lahari", Email = "lahari@gmail.com", PhoneNumber = "12345abc90", Password = "Password@123" }), Is.False);
        Assert.That(IsValid(new RegisterDto { Name = "Lahari", Email = "lahari@gmail.com", PhoneNumber = "987-654-3210", Password = "Password@123" }), Is.False);
    }

    [Test]
    public async Task GetProfile_AllowsAdminAndDoctor_AndReturnsOnlyUserDetailsWithoutOrders()
    {
        var method = typeof(AuthController).GetMethod(nameof(AuthController.GetProfile));
        Assert.That(method, Is.Not.Null);
        Assert.That(method!.GetParameters(), Is.Empty);

        var authAttr = method.GetCustomAttribute<AuthorizeAttribute>();
        Assert.That(authAttr, Is.Not.Null);
        var roles = authAttr!.Roles!.Split(',', StringSplitOptions.TrimEntries);
        Assert.That(roles, Is.EquivalentTo(new[] { UserRoles.Admin, UserRoles.Doctor }));

        using var context = CreateDbContext();
        await DbInitializer.InitializeAsync(context, NullLogger.Instance, new TestHostEnvironment());

        var repo = new UserRepository(context);
        var jwtSettings = new JwtSettings
        {
            SecretKey = "TestJwtSecretKey_MustBeAtLeast32CharactersLong!",
            Issuer = "TestIssuer",
            Audience = "TestAudience",
            ExpiryMinutes = 60
        };
        var authService = new AuthSvc(repo, jwtSettings);

        var admin = await context.Users.SingleAsync(u => u.Role == UserRoles.Admin);
        var doctor = await context.Users.SingleAsync(u => u.Role == UserRoles.Doctor);

        var adminController = new AuthController(authService)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, admin.UserId.ToString()),
                        new Claim(ClaimTypes.Role, UserRoles.Admin)
                    }, "Bearer"))
                }
            }
        };

        var adminOk = await adminController.GetProfile() as OkObjectResult;
        Assert.That(adminOk, Is.Not.Null);
        var adminPayload = adminOk!.Value as UserDto;
        Assert.That(adminPayload, Is.Not.Null);
        Assert.That(adminPayload!.UserId, Is.EqualTo(admin.UserId));
        Assert.That(adminPayload.Email, Is.EqualTo(admin.Email));
        Assert.That(adminPayload.PhoneNumber, Is.EqualTo(admin.PhoneNumber));
        Assert.That(adminPayload.Role, Is.EqualTo(UserRoles.Admin));

        var doctorController = new AuthController(authService)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, doctor.UserId.ToString()),
                        new Claim(ClaimTypes.Role, UserRoles.Doctor)
                    }, "Bearer"))
                }
            }
        };

        var doctorOk = await doctorController.GetProfile() as OkObjectResult;
        Assert.That(doctorOk, Is.Not.Null);
        var doctorPayload = doctorOk!.Value as UserDto;
        Assert.That(doctorPayload, Is.Not.Null);
        Assert.That(doctorPayload!.UserId, Is.EqualTo(doctor.UserId));
        Assert.That(doctorPayload.Email, Is.EqualTo(doctor.Email));
        Assert.That(doctorPayload.Role, Is.EqualTo(UserRoles.Doctor));

        // Missing claims -> 401 Unauthorized
        var anonController = new AuthController(authService)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        Assert.That(await anonController.GetProfile(), Is.InstanceOf<UnauthorizedObjectResult>());
    }
}
