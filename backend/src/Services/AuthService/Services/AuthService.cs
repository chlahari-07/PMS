using System.Text.RegularExpressions;
using AuthService.DTOs;
using AuthService.Models;
using AuthService.Repositories;
using AuthService.Security;
using Common;
using Microsoft.EntityFrameworkCore;

namespace AuthService.Services;

public interface IAuthService
{
    Task<(AuthResponseDto? Data, string? ErrorMessage, List<string>? Errors)> RegisterAsync(RegisterDto dto);
    Task<(AuthResponseDto? Data, string? ErrorMessage)> LoginAsync(LoginDto dto);
    Task<UserDto?> GetUserByIdAsync(int userId);
    Task<IEnumerable<UserDto>> GetAllUsersAsync();
    Task<(bool Found, bool IsValidRole, string Message)> ValidateUserRoleAsync(int userId, string expectedRole);
}

public class AuthService : IAuthService
{
    private readonly IUserRepository _userRepository;
    private readonly JwtSettings _jwtSettings;

    public AuthService(IUserRepository userRepository, JwtSettings jwtSettings)
    {
        _userRepository = userRepository;
        _jwtSettings = jwtSettings;
    }

    public async Task<(AuthResponseDto? Data, string? ErrorMessage, List<string>? Errors)> RegisterAsync(RegisterDto dto)
    {
        if (dto == null)
        {
            return (null, "Registration request cannot be null.", new List<string> { "Registration request cannot be null." });
        }

        var validationErrors = new List<string>();

        if (!ValidPersonNameAttribute.IsValidPersonName(dto.Name, out var normalizedName, out var nameError))
        {
            validationErrors.Add(nameError);
        }

        if (!ValidAllowedEmailAttribute.IsValidAllowedEmail(dto.Email, out var normalizedEmail, out var emailError))
        {
            validationErrors.Add(emailError);
        }

        if (!ValidPhoneNumberAttribute.IsValidPhoneNumber(dto.PhoneNumber, out var phoneError))
        {
            validationErrors.Add(phoneError);
        }

        if (!ValidPasswordAttribute.IsValidPassword(dto.Password, out var passwordError))
        {
            validationErrors.Add(passwordError);
        }

        if (validationErrors.Count > 0)
        {
            return (null, validationErrors[0], validationErrors);
        }

        if (await _userRepository.EmailExistsAsync(normalizedEmail))
        {
            return (null,
                "A user with this email address already exists.",
                new List<string> { "Email is already registered." });
        }

        var user = new User
        {
            Name = normalizedName,
            Email = normalizedEmail,
            PhoneNumber = dto.PhoneNumber.Trim(),
            PasswordHash = PasswordHasher.HashPassword(dto.Password),
            Role = UserRoles.Doctor,
            IsActive = true,
            CreatedDate = DateTime.UtcNow
        };

        User createdUser;
        try
        {
            createdUser = await _userRepository.AddAsync(user);
        }
        catch (DbUpdateException)
        {
            return (null,
                "A user with this email address already exists.",
                new List<string> { "Email is already registered." });
        }

        var token = JwtTokenGenerator.GenerateToken(
            createdUser.UserId,
            createdUser.Name,
            createdUser.Email,
            createdUser.Role,
            _jwtSettings);

        var response = new AuthResponseDto
        {
            UserId = createdUser.UserId,
            Name = createdUser.Name,
            Email = createdUser.Email,
            Role = createdUser.Role,
            Token = token,
            ExpiryDate = DateTime.UtcNow.AddMinutes(_jwtSettings.ExpiryMinutes)
        };

        return (response, null, null);
    }

    public async Task<(AuthResponseDto? Data, string? ErrorMessage)> LoginAsync(LoginDto dto)
    {
        if (dto == null || string.IsNullOrWhiteSpace(dto.Email) || string.IsNullOrWhiteSpace(dto.Password))
        {
            return (null, "Email and password are required.");
        }

        var user = await _userRepository.GetByEmailAsync(dto.Email);
        if (user == null || !PasswordHasher.VerifyPassword(dto.Password, user.PasswordHash))
        {
            return (null, "Invalid email or password.");
        }

        if (!user.IsActive)
        {
            return (null, "Account is deactivated. Please contact support.");
        }

        var token = JwtTokenGenerator.GenerateToken(
            user.UserId,
            user.Name,
            user.Email,
            user.Role,
            _jwtSettings);

        var response = new AuthResponseDto
        {
            UserId = user.UserId,
            Name = user.Name,
            Email = user.Email,
            Role = user.Role,
            Token = token,
            ExpiryDate = DateTime.UtcNow.AddMinutes(_jwtSettings.ExpiryMinutes)
        };

        return (response, null);
    }

    public async Task<UserDto?> GetUserByIdAsync(int userId)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
        {
            return null;
        }

        return new UserDto
        {
            UserId = user.UserId,
            Name = user.Name,
            Email = user.Email,
            PhoneNumber = user.PhoneNumber,
            Role = user.Role,
            IsActive = user.IsActive,
            CreatedDate = user.CreatedDate
        };
    }

    public async Task<IEnumerable<UserDto>> GetAllUsersAsync()
    {
        var users = await _userRepository.GetAllUsersAsync();
        return users.Select(u => new UserDto
        {
            UserId = u.UserId,
            Name = u.Name,
            Email = u.Email,
            PhoneNumber = u.PhoneNumber,
            Role = u.Role,
            IsActive = u.IsActive,
            CreatedDate = u.CreatedDate
        });
    }

    public async Task<(bool Found, bool IsValidRole, string Message)> ValidateUserRoleAsync(int userId, string expectedRole)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null || !user.IsActive)
        {
            return (false, false, "User not found or inactive.");
        }

        bool isValid = user.Role.Equals(expectedRole, StringComparison.OrdinalIgnoreCase);
        return (true, isValid, isValid ? "User role verified." : "Role mismatch.");
    }
}

