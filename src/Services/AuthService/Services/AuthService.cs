using System.ComponentModel.DataAnnotations;
using AuthService.DTOs;
using AuthService.Models;
using AuthService.Repositories;
using Microsoft.Extensions.Logging;
using PharmacyManagement.Common.Models;
using PharmacyManagement.Common.Security;

namespace AuthService.Services;

public interface IAuthService
{
    Task<ApiResponse<AuthResponseDto>> RegisterAsync(RegisterDto dto);
    Task<ApiResponse<AuthResponseDto>> LoginAsync(LoginDto dto);
    Task<ApiResponse<UserDto>> GetUserByIdAsync(int userId);
    Task<ApiResponse<IEnumerable<UserDto>>> GetAllUsersAsync();
    Task<ApiResponse<bool>> ValidateUserRoleAsync(int userId, string expectedRole);
}

public class AuthService : IAuthService
{
    private static readonly EmailAddressAttribute EmailValidator = new();
    private readonly IUserRepository _userRepository;
    private readonly JwtSettings _jwtSettings;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IUserRepository userRepository,
        JwtSettings jwtSettings,
        ILogger<AuthService> logger)
    {
        _userRepository = userRepository;
        _jwtSettings = jwtSettings;
        _logger = logger;
    }

    public async Task<ApiResponse<AuthResponseDto>> RegisterAsync(RegisterDto dto)
    {
        if (dto == null)
        {
            return ApiResponse<AuthResponseDto>.FailureResult("Registration payload is required.");
        }

        var validationErrors = new List<string>();
        if (string.IsNullOrWhiteSpace(dto.Name) || dto.Name.Trim().Length < 2)
        {
            validationErrors.Add("Name is required and must be at least 2 characters.");
        }

        if (string.IsNullOrWhiteSpace(dto.Email) || !EmailValidator.IsValid(dto.Email.Trim()))
        {
            validationErrors.Add("A valid email address is required.");
        }

        if (string.IsNullOrWhiteSpace(dto.PhoneNumber))
        {
            validationErrors.Add("Phone number is required.");
        }

        if (string.IsNullOrWhiteSpace(dto.Password) || dto.Password.Length < 6)
        {
            validationErrors.Add("Password is required and must be at least 6 characters long.");
        }

        if (validationErrors.Any())
        {
            return ApiResponse<AuthResponseDto>.FailureResult("Validation error.", validationErrors);
        }

        string normalizedEmail = dto.Email.Trim().ToLower();

        if (await _userRepository.EmailExistsAsync(normalizedEmail))
        {
            return ApiResponse<AuthResponseDto>.FailureResult(
                "A user with this email address already exists.",
                new List<string> { "Email is already registered." });
        }

        var user = new User
        {
            Name = dto.Name.Trim(),
            Email = normalizedEmail,
            PhoneNumber = dto.PhoneNumber.Trim(),
            PasswordHash = PasswordHasher.HashPassword(dto.Password),
            Role = UserRoles.Doctor,
            IsActive = true,
            CreatedDate = DateTime.UtcNow
        };

        var createdUser = await _userRepository.AddAsync(user);
        _logger.LogInformation("Registered new Doctor account with UserId {UserId}.", createdUser.UserId);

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

        return ApiResponse<AuthResponseDto>.SuccessResult(response, "User registered successfully.");
    }

    public async Task<ApiResponse<AuthResponseDto>> LoginAsync(LoginDto dto)
    {
        if (dto == null || string.IsNullOrWhiteSpace(dto.Email) || string.IsNullOrWhiteSpace(dto.Password))
        {
            return ApiResponse<AuthResponseDto>.FailureResult("Email and password are required.");
        }

        var user = await _userRepository.GetByEmailAsync(dto.Email.Trim());
        if (user == null || !PasswordHasher.VerifyPassword(dto.Password, user.PasswordHash))
        {
            _logger.LogWarning("Failed login attempt for email {Email}.", dto.Email.Trim());
            return ApiResponse<AuthResponseDto>.FailureResult("Invalid email or password.");
        }

        if (!user.IsActive)
        {
            return ApiResponse<AuthResponseDto>.FailureResult(
                "Account is deactivated. Please contact support.");
        }

        string selectedRole = dto.Role switch
        {
            0 => UserRoles.Admin,
            1 => UserRoles.Doctor,
            _ => string.Empty
        };

        if (string.IsNullOrEmpty(selectedRole))
        {
            return ApiResponse<AuthResponseDto>.FailureResult("Invalid role selection. Must be 0 (Admin) or 1 (Doctor).");
        }

        // Verify selected role matches database role
        if (!user.Role.Equals(selectedRole, StringComparison.OrdinalIgnoreCase))
        {
            return ApiResponse<AuthResponseDto>.FailureResult("Selected role does not match your account.");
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

        return ApiResponse<AuthResponseDto>.SuccessResult(response, "Login successful.");
    }

    public async Task<ApiResponse<UserDto>> GetUserByIdAsync(int userId)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
        {
            return ApiResponse<UserDto>.FailureResult("User not found.");
        }

        var dto = new UserDto
        {
            UserId = user.UserId,
            Name = user.Name,
            Email = user.Email,
            PhoneNumber = user.PhoneNumber,
            Role = user.Role,
            IsActive = user.IsActive,
            CreatedDate = user.CreatedDate
        };

        return ApiResponse<UserDto>.SuccessResult(dto);
    }

    public async Task<ApiResponse<IEnumerable<UserDto>>> GetAllUsersAsync()
    {
        var users = await _userRepository.GetAllUsersAsync();
        var dtos = users.Select(u => new UserDto
        {
            UserId = u.UserId,
            Name = u.Name,
            Email = u.Email,
            PhoneNumber = u.PhoneNumber,
            Role = u.Role,
            IsActive = u.IsActive,
            CreatedDate = u.CreatedDate
        });

        return ApiResponse<IEnumerable<UserDto>>.SuccessResult(dtos, "Users retrieved successfully.");
    }

    public async Task<ApiResponse<bool>> ValidateUserRoleAsync(int userId, string expectedRole)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null || !user.IsActive)
        {
            return ApiResponse<bool>.FailureResult("User not found or inactive.");
        }

        bool isValid = user.Role.Equals(expectedRole, StringComparison.OrdinalIgnoreCase);
        return ApiResponse<bool>.SuccessResult(isValid, isValid ? "User role verified." : "Role mismatch.");
    }
}

public class AuthServiceClass : AuthService
{
    public AuthServiceClass(
        IUserRepository userRepository,
        JwtSettings jwtSettings,
        ILogger<AuthService> logger) : base(userRepository, jwtSettings, logger) { }
}
