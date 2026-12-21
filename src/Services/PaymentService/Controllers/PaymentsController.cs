using System.Security.Claims;
using Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PaymentService.DTOs;
using PaymentService.Models;
using PaymentService.Security;
using PaymentService.Services;

namespace PaymentService.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PaymentsController : ControllerBase
{
    private readonly IPaymentService _paymentService;

    public PaymentsController(IPaymentService paymentService)
    {
        _paymentService = paymentService;
    }

    /// <summary>
    /// Simulate payment (Success or Failure) for the logged-in doctor's current unpaid Pending order (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpPost("simulate")]
    [ProducesResponseType(typeof(PaymentResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> SimulatePayment([FromBody] SimulatePaymentRequest request)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(new { message = "Validation failed.", errors });
        }

        var (userId, role) = ExtractCallerIdentity();
        if (!userId.HasValue || userId.Value <= 0)
        {
            return Unauthorized(new { message = "Doctor ID could not be identified from authentication token." });
        }

        var (data, statusCode, errorMessage) = await _paymentService.SimulatePaymentAsync(request, userId.Value, role);
        return data != null ? Ok(data) : StatusCode(statusCode, new { message = errorMessage });
    }

    /// <summary>
    /// Get payment details for an order (Owning Doctor or Admin)
    /// </summary>
    [Authorize]
    [HttpGet("order/{orderId:int}")]
    [ProducesResponseType(typeof(PaymentResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetPaymentByOrderId(int orderId)
    {
        if (orderId <= 0)
        {
            return BadRequest(new { message = "Order ID must be greater than zero." });
        }

        var (userId, role) = ExtractCallerIdentity();
        var (data, statusCode, errorMessage) = await _paymentService.GetPaymentByOrderIdAsync(orderId, userId, role);
        return data != null ? Ok(data) : StatusCode(statusCode, new { message = errorMessage });
    }

    /// <summary>
    /// Check payment status for an order (Owning Doctor or Admin)
    /// </summary>
    [Authorize]
    [HttpGet("order/{orderId:int}/status")]
    [ProducesResponseType(typeof(PaymentStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetPaymentStatusByOrderId(int orderId)
    {
        if (orderId <= 0)
        {
            return BadRequest(new { message = "Order ID must be greater than zero." });
        }

        var (userId, role) = ExtractCallerIdentity();
        var (data, statusCode, errorMessage) = await _paymentService.GetPaymentStatusByOrderIdAsync(orderId, userId, role);
        return data != null ? Ok(data) : StatusCode(statusCode, new { message = errorMessage });
    }

    /// <summary>
    /// Get logged-in doctor's payment history (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpGet("my-payments")]
    [ProducesResponseType(typeof(IEnumerable<PaymentResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetMyPayments()
    {
        var (userId, _) = ExtractCallerIdentity();
        if (!userId.HasValue || userId.Value <= 0)
        {
            return Unauthorized(new { message = "Unauthorized doctor token." });
        }

        var (data, statusCode, errorMessage) = await _paymentService.GetMyPaymentsAsync(userId.Value);
        return data != null ? Ok(data) : StatusCode(statusCode, new { message = errorMessage });
    }

    /// <summary>
    /// Internal backend-only endpoint to retrieve all payment records (SaleReportService -> PaymentService).
    /// Hidden from public Swagger UI and blocked for frontend JWT callers.
    /// </summary>
    [InternalOnlyAuthorize]
    [ApiExplorerSettings(IgnoreApi = true)]
    [HttpGet("internal")]
    public async Task<IActionResult> GetAllPaymentsInternal()
    {
        var payments = await _paymentService.GetAllPaymentsAsync();
        return Ok(payments);
    }

    /// <summary>
    /// Internal backend-only payment cancellation hook called by OrderService when an unpaid order is cancelled.
    /// Hidden from Swagger UI and blocked for frontend JWT callers.
    /// </summary>
    [InternalOnlyAuthorize]
    [ApiExplorerSettings(IgnoreApi = true)]
    [HttpPost("internal/order/{orderId:int}/cancel")]
    public async Task<IActionResult> CancelOrderPaymentsInternal(int orderId)
    {
        var (success, statusCode, errorMessage) = await _paymentService.CancelPaymentsForOrderInternalAsync(orderId);
        return success ? Ok(true) : StatusCode(statusCode, new { message = errorMessage });
    }

    private (int? UserId, string? Role) ExtractCallerIdentity()
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        int? userId = int.TryParse(userIdClaim, out var parsed) ? parsed : null;
        var role = User.FindFirstValue(ClaimTypes.Role);
        return (userId, role);
    }
}
