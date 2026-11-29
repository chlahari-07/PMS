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
    /// Simulate payment (Success or Failure) and handle retries on the same OrderId (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpPost("simulate")]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponseDto>), StatusCodes.Status200OK)]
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
            return BadRequest(ApiResponse<PaymentResponseDto>.FailureResult("Validation failed.", errors));
        }

        var (userId, role) = ExtractCallerIdentity();
        if (!userId.HasValue || userId.Value <= 0)
        {
            return Unauthorized(ApiResponse<PaymentResponseDto>.FailureResult("Doctor ID could not be identified from authentication token."));
        }

        var result = await _paymentService.SimulatePaymentAsync(request, userId.Value, role);
        return StatusCode(result.StatusCode, result.Response);
    }

    /// <summary>
    /// Get payment details for an order (Owning Doctor or Admin)
    /// </summary>
    [Authorize]
    [HttpGet("order/{orderId:int}")]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetPaymentByOrderId(int orderId)
    {
        var (userId, role) = ExtractCallerIdentity();
        var result = await _paymentService.GetPaymentByOrderIdAsync(orderId, userId, role);
        return StatusCode(result.StatusCode, result.Response);
    }

    /// <summary>
    /// Get logged-in doctor's payment history (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpGet("my-payments")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<PaymentResponseDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetMyPayments()
    {
        var (userId, _) = ExtractCallerIdentity();
        if (!userId.HasValue || userId.Value <= 0)
        {
            return Unauthorized(ApiResponse<IEnumerable<PaymentResponseDto>>.FailureResult("Unauthorized doctor token."));
        }

        var result = await _paymentService.GetMyPaymentsAsync(userId.Value);
        return StatusCode(result.StatusCode, result.Response);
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
        var result = await _paymentService.GetAllPaymentsAsync();
        return StatusCode(result.StatusCode, result.Response);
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
        var result = await _paymentService.CancelPaymentsForOrderInternalAsync(orderId);
        return StatusCode(result.StatusCode, result.Response);
    }

    private (int? UserId, string? Role) ExtractCallerIdentity()
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        int? userId = int.TryParse(userIdClaim, out var parsed) ? parsed : null;
        var role = User.FindFirstValue(ClaimTypes.Role);
        return (userId, role);
    }
}
