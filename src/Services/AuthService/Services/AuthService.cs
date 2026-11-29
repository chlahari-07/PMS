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
    Task<ApiResponse<AuthResponseDto>> RegisterAsync(RegisterDto dto);
    Task<ApiResponse<AuthResponseDto>> LoginAsync(LoginDto dto);
    Task<ApiResponse<UserDto>> GetUserByIdAsync(int userId);
    Task<ApiResponse<IEnumerable<UserDto>>> GetAllUsersAsync();
    Task<ApiResponse<bool>> ValidateUserRoleAsync(int userId, string expectedRole);
}

public class AuthService : IAuthService
{
    private static readonly Regex NameRegex = new(@"^[A-Za-z]{2,100}$", RegexOptions.Compiled);
    private static readonly Regex AllowedEmailRegex = new(
        @"^[A-Za-z0-9._%+-]+@(gmail\.com|outlook\.com|pharmacy\.com|yahoo\.com)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly IUserRepository _userRepository;
    private readonly JwtSettings _jwtSettings;

    public AuthService(IUserRepository userRepository, JwtSettings jwtSettings)
    {
        _userRepository = userRepository;
        _jwtSettings = jwtSettings;
    }

    public async Task<ApiResponse<AuthResponseDto>> RegisterAsync(RegisterDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Name) || !NameRegex.IsMatch(dto.Name))
        {
            return ApiResponse<AuthResponseDto>.FailureResult(
                "Name must contain only English letters (A-Z, a-z) with length between 2 and 100 characters and no spaces, numbers, or special characters.");
        }

        var email = dto.Email?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(email) || !AllowedEmailRegex.IsMatch(email))
        {
            return ApiResponse<AuthResponseDto>.FailureResult(
                "Email must be a valid address from gmail.com, outlook.com, pharmacy.com, or yahoo.com.");
        }

        if (!ValidPhoneNumberAttribute.IsValidPhoneNumber(dto.PhoneNumber, out var phoneError))
        {
            return ApiResponse<AuthResponseDto>.FailureResult(phoneError);
        }

        if (await _userRepository.EmailExistsAsync(email))
        {
            return ApiResponse<AuthResponseDto>.FailureResult(
                "A user with this email address already exists.",
                new List<string> { "Email is already registered." });
        }

        var user = new User
        {
            Name = dto.Name,
            Email = email.ToLower(),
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
            return ApiResponse<AuthResponseDto>.FailureResult(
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

        return ApiResponse<AuthResponseDto>.SuccessResult(response, "User registered successfully.");
    }

    public async Task<ApiResponse<AuthResponseDto>> LoginAsync(LoginDto dto)
    {
        var user = await _userRepository.GetByEmailAsync(dto.Email);
        if (user == null || !PasswordHasher.VerifyPassword(dto.Password, user.PasswordHash))
        {
            return ApiResponse<AuthResponseDto>.FailureResult(
                "Invalid email or password.");
        }

        if (!user.IsActive)
        {
            return ApiResponse<AuthResponseDto>.FailureResult(
                "Account is deactivated. Please contact support.");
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

