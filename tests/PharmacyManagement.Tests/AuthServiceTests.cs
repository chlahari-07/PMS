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
    public async Task RegisterAndLogin_EnforcesUniqueEmailAndRoleMatching()
    {
        using var context = CreateDbContext();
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
            Name = "Dr. Jane Doe",
            Email = "Jane.Doe@Pharmacy.com",
            PhoneNumber = "+1555000111",
            Password = "Password@123"
        });
        Assert.That(reg.Success, Is.True);
        Assert.That(reg.Data!.Role, Is.EqualTo(UserRoles.Doctor));
        Assert.That(reg.Data.Token, Is.Not.Empty);

        // Duplicate email (case-insensitive)
        var dup = await authService.RegisterAsync(new RegisterDto
        {
            Name = "Dr. Jane",
            Email = "jane.doe@pharmacy.com",
            PhoneNumber = "+1555000111",
            Password = "Password@123"
        });
        Assert.That(dup.Success, Is.False);

        // Login with wrong role (0 = Admin) fails
        var wrongRole = await authService.LoginAsync(new LoginDto
        {
            Email = "jane.doe@pharmacy.com",
            Password = "Password@123",
            Role = 0
        });
        Assert.That(wrongRole.Success, Is.False);

        // Login with Doctor role (1 = Doctor) succeeds
        var okLogin = await authService.LoginAsync(new LoginDto
        {
            Email = "jane.doe@pharmacy.com",
            Password = "Password@123",
            Role = 1
        });
        Assert.That(okLogin.Success, Is.True);
        Assert.That(okLogin.Data!.Token, Is.Not.Empty);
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
        var adminPayload = adminOk!.Value as ApiResponse<UserDto>;
        Assert.That(adminPayload, Is.Not.Null);
        Assert.That(adminPayload!.Success, Is.True);
        Assert.That(adminPayload.Data!.UserId, Is.EqualTo(admin.UserId));
        Assert.That(adminPayload.Data.Email, Is.EqualTo(admin.Email));
        Assert.That(adminPayload.Data.PhoneNumber, Is.EqualTo(admin.PhoneNumber));
        Assert.That(adminPayload.Data.Role, Is.EqualTo(UserRoles.Admin));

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
        var doctorPayload = doctorOk!.Value as ApiResponse<UserDto>;
        Assert.That(doctorPayload, Is.Not.Null);
        Assert.That(doctorPayload!.Success, Is.True);
        Assert.That(doctorPayload.Data!.UserId, Is.EqualTo(doctor.UserId));
        Assert.That(doctorPayload.Data.Email, Is.EqualTo(doctor.Email));
        Assert.That(doctorPayload.Data.Role, Is.EqualTo(UserRoles.Doctor));

        // Missing claims -> 401 Unauthorized
        var anonController = new AuthController(authService)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        Assert.That(await anonController.GetProfile(), Is.InstanceOf<UnauthorizedObjectResult>());
    }
}
