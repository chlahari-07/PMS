using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using AuthService.DTOs;
using AuthService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PharmacyManagement.Common.Models;
using PharmacyManagement.Common.Security;

namespace AuthService.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly ILogger<AuthController> _logger;

    public AuthController(IAuthService authService, ILogger<AuthController> logger)
    {
        _authService = authService;
        _logger = logger;
    }

    /// <summary>
    /// User Signup (Admin or Doctor)
    /// </summary>
    [HttpPost("register")]
    [ProducesResponseType(typeof(ApiResponse<AuthResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<AuthResponseDto>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register([FromBody] RegisterDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(ApiResponse<AuthResponseDto>.FailureResult("Validation error", errors));
        }

        var result = await _authService.RegisterAsync(dto);
        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Ok(result);
    }

    /// <summary>
    /// User Login (Admin or Doctor)
    /// </summary>
    [HttpPost("login")]
    [ProducesResponseType(typeof(ApiResponse<AuthResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<AuthResponseDto>), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(ApiResponse<AuthResponseDto>.FailureResult("Validation error", errors));
        }

        var result = await _authService.LoginAsync(dto);
        if (!result.Success)
        {
            return Unauthorized(result);
        }

        return Ok(result);
    }

/// <summary>
/// Get the logged-in doctor's profile and order history
/// </summary>
[Authorize(Roles = UserRoles.Doctor)]
[HttpGet("profile")]
[ProducesResponseType(typeof(ApiResponse<DoctorProfileDto>), StatusCodes.Status200OK)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
public async Task<IActionResult> GetProfile(
    [FromServices] IHttpClientFactory httpClientFactory)
{
    // 1. Extract Doctor ID from JWT
    var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
 
    if (string.IsNullOrEmpty(userIdClaim) ||
        !int.TryParse(userIdClaim, out int userId))
    {
        return Unauthorized(
            ApiResponse<DoctorProfileDto>.FailureResult(
                "Invalid token claims."));
    }
 
    // 2. Get Doctor details from AuthService
    var userResult = await _authService.GetUserByIdAsync(userId);
 
    if (!userResult.Success || userResult.Data == null)
    {
        return NotFound(
            ApiResponse<DoctorProfileDto>.FailureResult(
                "Doctor profile not found."));
    }
 
    // 3. Create HttpClient for OrderService
    var client = httpClientFactory.CreateClient("OrderService");
 
    // 4. Forward the same JWT token to OrderService
    var authorizationHeader = Request.Headers.Authorization.ToString();
 
    if (string.IsNullOrWhiteSpace(authorizationHeader))
    {
        return Unauthorized(
            ApiResponse<DoctorProfileDto>.FailureResult(
                "Authorization token is missing."));
    }
 
    try
    {
        // 5. Fetch orders belonging to the logged-in Doctor without mutating shared client headers
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/Orders/my-orders");
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(authorizationHeader);
        var orderResponse = await client.SendAsync(request);

        if (!orderResponse.IsSuccessStatusCode)
        {
            _logger.LogWarning("OrderService returned {StatusCode} while retrieving profile orders for Doctor {DoctorId}.",
                orderResponse.StatusCode, userId);
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                ApiResponse<DoctorProfileDto>.FailureResult(
                    "Unable to retrieve Doctor order history."));
        }

        var orderResult =
            await orderResponse.Content.ReadFromJsonAsync<
                ApiResponse<List<DoctorOrderDto>>>();

        if (orderResult == null || !orderResult.Success)
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                ApiResponse<DoctorProfileDto>.FailureResult(
                    "Unable to retrieve Doctor order history."));
        }

        // 6. Exclude unfinished carts from previous order history
        var previousOrders = (orderResult.Data ?? new List<DoctorOrderDto>())
            .Where(o => !string.Equals(
                o.Status,
                "Cart",
                StringComparison.OrdinalIgnoreCase))
            .ToList();

        // 7. Combine Doctor details and previous orders
        var profile = new DoctorProfileDto
        {
            User = userResult.Data,
            Orders = previousOrders
        };

        return Ok(
            ApiResponse<DoctorProfileDto>.SuccessResult(
                profile,
                "Doctor profile and order history retrieved successfully."));
    }
    catch (HttpRequestException ex)
    {
        _logger.LogError(ex, "OrderService connection failed while retrieving profile for Doctor {DoctorId}.", userId);
        return StatusCode(
            StatusCodes.Status503ServiceUnavailable,
            ApiResponse<DoctorProfileDto>.FailureResult(
                "OrderService is currently unavailable."));
    }
    catch (TaskCanceledException ex)
    {
        _logger.LogError(ex, "OrderService request timed out while retrieving profile for Doctor {DoctorId}.", userId);
        return StatusCode(
            StatusCodes.Status503ServiceUnavailable,
            ApiResponse<DoctorProfileDto>.FailureResult(
                "OrderService request timed out."));
    }
}
    /// <summary>
    /// Validate if a given user is a Doctor (inter-service or Admin endpoint)
    /// </summary>
    [InternalOrAdminAuthorize]
    [HttpGet("validate-doctor/{doctorId:int}")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ValidateDoctor(int doctorId)
    {
        var result = await _authService.ValidateUserRoleAsync(doctorId, UserRoles.Doctor);
        if (!result.Success)
        {
            return NotFound(result);
        }

        return Ok(result);
    }

    /// <summary>
    /// Get user by ID
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("users/{userId:int}")]
    [ProducesResponseType(typeof(ApiResponse<UserDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUserById(int userId)
    {
        var result = await _authService.GetUserByIdAsync(userId);
        if (!result.Success)
        {
            return NotFound(result);
        }

        return Ok(result);
    }

    /// <summary>
    /// View all registered users (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("users")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<UserDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAllUsers()
    {
        var result = await _authService.GetAllUsersAsync();
        return Ok(result);
    }
}
