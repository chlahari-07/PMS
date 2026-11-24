using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using AuthService.Data;
using AuthService.DTOs;
using AuthService.Models;
using AuthService.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using NUnit.Framework;
using PharmacyManagement.Common.Models;
using PharmacyManagement.Common.Security;
using AuthSvc = AuthService.Services.AuthService;

namespace AuthService.Tests;

[TestFixture]
public class AuthServiceTests
{
    private Mock<IUserRepository> _userRepositoryMock = null!;
    private JwtSettings _jwtSettings = null!;
    private Mock<ILogger<AuthSvc>> _loggerMock = null!;
    private AuthSvc _authService = null!;

    [SetUp]
    public void SetUp()
    {
        _userRepositoryMock = new Mock<IUserRepository>();
        _jwtSettings = new JwtSettings
        {
            SecretKey = "UnitTest_JwtSecretKey_MustBeAtLeast32CharactersLong_2026!",
            Issuer = "PharmacyManagementAuthService",
            Audience = "PharmacyManagementMicroservices",
            ExpiryMinutes = 60
        };
        _loggerMock = new Mock<ILogger<AuthSvc>>();
        _authService = new AuthSvc(_userRepositoryMock.Object, _jwtSettings, _loggerMock.Object);
    }

    [Test]
    public async Task RegisterAsync_ValidRequest_ReturnsSuccessWithDoctorRoleAndJwt()
    {
        // Arrange
        var dto = new RegisterDto
        {
            Name = "Dr. Jane Doe",
            Email = "Jane.Doe@Hospital.com",
            PhoneNumber = "+1555000111",
            Password = "StrongPassword@123"
        };

        _userRepositoryMock
            .Setup(r => r.EmailExistsAsync("jane.doe@hospital.com"))
            .ReturnsAsync(false);

        User? savedUser = null;
        _userRepositoryMock
            .Setup(r => r.AddAsync(It.IsAny<User>()))
            .Callback<User>(u =>
            {
                u.UserId = 10;
                savedUser = u;
            })
            .ReturnsAsync((User u) => u);

        // Act
        var result = await _authService.RegisterAsync(dto);

        // Assert
        Assert.That(result.Success, Is.True);
        Assert.That(result.Data, Is.Not.Null);
        Assert.That(result.Data!.Email, Is.EqualTo("jane.doe@hospital.com"));
        Assert.That(result.Data.Role, Is.EqualTo(UserRoles.Doctor));
        Assert.That(result.Data.Token, Is.Not.Null.And.Not.Empty);
        Assert.That(savedUser, Is.Not.Null);
        Assert.That(savedUser!.PasswordHash, Is.Not.EqualTo(dto.Password));
        Assert.That(PasswordHasher.VerifyPassword(dto.Password, savedUser.PasswordHash), Is.True);
    }

    [Test]
    public async Task RegisterAsync_DuplicateEmail_ReturnsFailureWithoutAddingUser()
    {
        // Arrange
        var dto = new RegisterDto
        {
            Name = "Dr. Duplicate",
            Email = "existing@pharmacy.com",
            PhoneNumber = "+1555000222",
            Password = "Password@123"
        };

        _userRepositoryMock
            .Setup(r => r.EmailExistsAsync("existing@pharmacy.com"))
            .ReturnsAsync(true);

        // Act
        var result = await _authService.RegisterAsync(dto);

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("already exists").IgnoreCase);
        _userRepositoryMock.Verify(r => r.AddAsync(It.IsAny<User>()), Times.Never);
    }

    [Test]
    public async Task RegisterAsync_InvalidEmail_ReturnsFailureWithoutCallingRepository()
    {
        // Arrange
        var dto = new RegisterDto
        {
            Name = "Dr. Invalid Email",
            Email = "not-a-valid-email",
            PhoneNumber = "+1555000333",
            Password = "Password@123"
        };

        // Act
        var result = await _authService.RegisterAsync(dto);

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Errors, Has.Some.Contains("email").IgnoreCase);
        _userRepositoryMock.Verify(r => r.AddAsync(It.IsAny<User>()), Times.Never);
    }

    [Test]
    public async Task RegisterAsync_MissingRequiredFields_ReturnsFailure()
    {
        // Arrange
        var dto = new RegisterDto
        {
            Name = "",
            Email = "",
            PhoneNumber = "",
            Password = "123"
        };

        // Act
        var result = await _authService.RegisterAsync(dto);

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Errors.Count, Is.GreaterThanOrEqualTo(3));
        _userRepositoryMock.Verify(r => r.AddAsync(It.IsAny<User>()), Times.Never);
    }

    [Test]
    public void PasswordHasher_HashesWithSaltAndVerifiesCorrectly()
    {
        // Arrange
        const string password = "PharmacySecret@2026";

        // Act
        var hash1 = PasswordHasher.HashPassword(password);
        var hash2 = PasswordHasher.HashPassword(password);

        // Assert
        Assert.That(hash1, Is.Not.EqualTo(password));
        Assert.That(hash1, Is.Not.EqualTo(hash2));
        Assert.That(PasswordHasher.VerifyPassword(password, hash1), Is.True);
        Assert.That(PasswordHasher.VerifyPassword("WrongPassword", hash1), Is.False);
    }

    [Test]
    public async Task LoginAsync_ValidCredentialsAndMatchingRole_ReturnsSuccessWithValidJwt()
    {
        // Arrange
        var user = new User
        {
            UserId = 2,
            Name = "Dr. Robert Smith",
            Email = "doctor@pharmacy.com",
            PasswordHash = PasswordHasher.HashPassword("Doctor@123"),
            Role = UserRoles.Doctor,
            IsActive = true
        };

        _userRepositoryMock
            .Setup(r => r.GetByEmailAsync("doctor@pharmacy.com"))
            .ReturnsAsync(user);

        var dto = new LoginDto
        {
            Email = "doctor@pharmacy.com",
            Password = "Doctor@123",
            Role = 1
        };

        // Act
        var result = await _authService.LoginAsync(dto);

        // Assert
        Assert.That(result.Success, Is.True);
        Assert.That(result.Data, Is.Not.Null);
        Assert.That(result.Data!.Role, Is.EqualTo(UserRoles.Doctor));

        var handler = new JwtSecurityTokenHandler();
        var jwt = handler.ReadJwtToken(result.Data.Token);
        Assert.That(jwt.Issuer, Is.EqualTo(_jwtSettings.Issuer));
        Assert.That(jwt.Audiences, Does.Contain(_jwtSettings.Audience));
        Assert.That(jwt.Claims.First(c => c.Type == ClaimTypes.Role || c.Type == "role").Value, Is.EqualTo(UserRoles.Doctor));
        Assert.That(jwt.Claims.First(c => c.Type == ClaimTypes.NameIdentifier || c.Type == "nameid").Value, Is.EqualTo("2"));
    }

    [Test]
    public async Task LoginAsync_IncorrectPassword_ReturnsFailure()
    {
        // Arrange
        var user = new User
        {
            UserId = 1,
            Name = "Admin",
            Email = "admin@pharmacy.com",
            PasswordHash = PasswordHasher.HashPassword("Admin@123"),
            Role = UserRoles.Admin,
            IsActive = true
        };

        _userRepositoryMock
            .Setup(r => r.GetByEmailAsync("admin@pharmacy.com"))
            .ReturnsAsync(user);

        // Act
        var result = await _authService.LoginAsync(new LoginDto
        {
            Email = "admin@pharmacy.com",
            Password = "WrongPassword!",
            Role = 0
        });

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Data, Is.Null);
        Assert.That(result.Message, Does.Contain("Invalid").IgnoreCase);
    }

    [Test]
    public async Task LoginAsync_NonexistentUserOrRoleMismatch_ReturnsFailure()
    {
        // Arrange
        var doctorUser = new User
        {
            UserId = 2,
            Name = "Doctor",
            Email = "doctor@pharmacy.com",
            PasswordHash = PasswordHasher.HashPassword("Doctor@123"),
            Role = UserRoles.Doctor,
            IsActive = true
        };

        _userRepositoryMock.Setup(r => r.GetByEmailAsync("doctor@pharmacy.com")).ReturnsAsync(doctorUser);
        _userRepositoryMock.Setup(r => r.GetByEmailAsync("missing@pharmacy.com")).ReturnsAsync((User?)null);

        // Act
        var roleMismatchResult = await _authService.LoginAsync(new LoginDto
        {
            Email = "doctor@pharmacy.com",
            Password = "Doctor@123",
            Role = 0 // Attempting Admin login with Doctor account
        });

        var missingUserResult = await _authService.LoginAsync(new LoginDto
        {
            Email = "missing@pharmacy.com",
            Password = "Password@123",
            Role = 1
        });

        // Assert
        Assert.That(roleMismatchResult.Success, Is.False);
        Assert.That(roleMismatchResult.Message, Does.Contain("role").IgnoreCase);
        Assert.That(missingUserResult.Success, Is.False);
    }

    [Test]
    public void JwtTokenGenerator_GeneratesTokenWithExpectedClaims()
    {
        // Act
        var token = JwtTokenGenerator.GenerateToken(7, "Admin User", "admin@pharmacy.com", UserRoles.Admin, _jwtSettings);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        // Assert
        Assert.That(jwt.Claims.First(c => c.Type == ClaimTypes.NameIdentifier || c.Type == "nameid").Value, Is.EqualTo("7"));
        Assert.That(jwt.Claims.First(c => c.Type == ClaimTypes.Email || c.Type == "email").Value, Is.EqualTo("admin@pharmacy.com"));
        Assert.That(jwt.Claims.First(c => c.Type == ClaimTypes.Role || c.Type == "role").Value, Is.EqualTo(UserRoles.Admin));
    }

    [Test]
    public async Task DbInitializer_WhenDoctorAlreadyExists_StillSeedsMissingAdminWithoutDuplicates()
    {
        // Arrange
        var options = new DbContextOptionsBuilder<AuthDbContext>()
            .UseInMemoryDatabase($"AuthSeedTest_{Guid.NewGuid()}")
            .Options;

        await using var context = new AuthDbContext(options);
        context.Users.Add(new User
        {
            Name = "Dr. Robert Smith",
            Email = "doctor@pharmacy.com",
            PhoneNumber = "+1987654321",
            PasswordHash = PasswordHasher.HashPassword("Doctor@123"),
            Role = UserRoles.Doctor,
            IsActive = true
        });
        await context.SaveChangesAsync();

        var logger = Mock.Of<ILogger>();
        var env = Mock.Of<IHostEnvironment>();

        // Act
        await DbInitializer.InitializeAsync(context, logger, env);
        await DbInitializer.InitializeAsync(context, logger, env); // Run twice to verify idempotency

        // Assert
        var users = await context.Users.ToListAsync();
        Assert.That(users, Has.Count.EqualTo(2));
        Assert.That(users.Count(u => u.Email == "admin@pharmacy.com" && u.Role == UserRoles.Admin), Is.EqualTo(1));
        Assert.That(users.Count(u => u.Email == "doctor@pharmacy.com" && u.Role == UserRoles.Doctor), Is.EqualTo(1));
    }
}
