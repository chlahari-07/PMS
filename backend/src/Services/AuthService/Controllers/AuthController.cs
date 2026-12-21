using System.Security.Claims;
using AuthService.DTOs;
using AuthService.Services;
using Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AuthService.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    /// <summary>
    /// Doctor Signup
    /// </summary>
    [HttpPost("register")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register([FromBody] RegisterDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(new { message = "Validation error", errors });
        }

        var (data, errorMessage, errorsList) = await _authService.RegisterAsync(dto);
        if (data == null)
        {
            if (errorMessage != null && errorMessage.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                return Conflict(errorsList != null
                    ? new { message = errorMessage, errors = errorsList }
                    : new { message = errorMessage });
            }

            return BadRequest(errorsList != null
                ? new { message = errorMessage, errors = errorsList }
                : new { message = errorMessage });
        }

        return Ok(data);
    }

    /// <summary>
    /// User Login (Admin or Doctor)
    /// </summary>
    [HttpPost("login")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(new { message = "Validation error", errors });
        }

        var (data, errorMessage) = await _authService.LoginAsync(dto);
        if (data == null)
        {
            return Unauthorized(new { message = errorMessage });
        }

        return Ok(data);
    }

    /// <summary>
    /// Get the logged-in user's profile (Admin or Doctor)
    /// </summary>
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Doctor}")]
    [HttpGet("profile")]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProfile()
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userIdClaim) ||
            !int.TryParse(userIdClaim, out int userId))
        {
            return Unauthorized(new { message = "Invalid token claims." });
        }

        var user = await _authService.GetUserByIdAsync(userId);

        if (user == null)
        {
            return NotFound(new { message = "User profile not found." });
        }

        return Ok(user);
    }
    /// <summary>
    /// Validate if a given user is a Doctor (inter-service endpoint)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("validate-doctor/{doctorId:int}")]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ValidateDoctor(int doctorId)
    {
        if (doctorId <= 0)
        {
            return BadRequest(new { message = "Doctor ID must be greater than zero." });
        }

        var (found, isValidRole, message) = await _authService.ValidateUserRoleAsync(doctorId, UserRoles.Doctor);
        if (!found)
        {
            return NotFound(new { message });
        }

        return Ok(isValidRole);
    }

    /// <summary>
    /// Get user by ID
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("users/{userId:int}")]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUserById(int userId)
    {
        if (userId <= 0)
        {
            return BadRequest(new { message = "User ID must be greater than zero." });
        }

        var user = await _authService.GetUserByIdAsync(userId);
        if (user == null)
        {
            return NotFound(new { message = "User not found." });
        }

        return Ok(user);
    }

    /// <summary>
    /// View all registered users (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("users")]
    [ProducesResponseType(typeof(IEnumerable<UserDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAllUsers()
    {
        var users = await _authService.GetAllUsersAsync();
        return Ok(users);
    }
}
