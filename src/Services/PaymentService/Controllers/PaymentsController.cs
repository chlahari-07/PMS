using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PaymentService.DTOs;
using PaymentService.Services;
using PharmacyManagement.Common.Models;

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
    /// Process payment for an order (Doctor checkout process)
    /// </summary>
    [Authorize]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ProcessPayment([FromBody] ProcessPaymentDto dto)
    {
        if (dto == null || !ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(ApiResponse<PaymentResponseDto>.FailureResult("Validation failed.", errors));
        }

        var doctorId = GetAuthenticatedDoctorIdIfDoctorRole();
        var result = await _paymentService.ProcessPaymentAsync(dto, doctorId);
        return MapFailureOrOk(result);
    }

    /// <summary>
    /// Payment Simulation: Simulates payment gateway processing (Doctor user)
    /// </summary>
    [Authorize]
    [HttpPost("simulate")]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> SimulatePayment([FromBody] SimulatePaymentDto dto)
    {
        if (dto == null || !ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(ApiResponse<PaymentResponseDto>.FailureResult("Validation failed.", errors));
        }

        var doctorId = GetAuthenticatedDoctorIdIfDoctorRole();
        var result = await _paymentService.SimulatePaymentAsync(dto, doctorId);
        return MapFailureOrOk(result);
    }

    /// <summary>
    /// Get payment details for a specific Order ID (1:1 relationship)
    /// </summary>
    [Authorize]
    [HttpGet("order/{orderId:int}")]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPaymentByOrderId(int orderId)
    {
        var result = await _paymentService.GetPaymentByOrderIdAsync(orderId);
        if (!result.Success) return NotFound(result);
        return Ok(result);
    }

    /// <summary>
    /// Get payment details by Payment ID
    /// </summary>
    [Authorize]
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPaymentById(int id)
    {
        var result = await _paymentService.GetPaymentByIdAsync(id);
        if (!result.Success) return NotFound(result);
        return Ok(result);
    }

    /// <summary>
    /// View all payment transactions (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<PaymentResponseDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllPayments()
    {
        var result = await _paymentService.GetAllPaymentsAsync();
        return Ok(result);
    }

    /// <summary>
    /// Manually update payment status (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPut("{id:int}/status")]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdatePaymentStatus(int id, [FromBody] UpdatePaymentStatusDto dto)
    {
        if (dto == null || !ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(ApiResponse<PaymentResponseDto>.FailureResult("Validation failed.", errors));
        }

        var result = await _paymentService.UpdatePaymentStatusAsync(id, dto.PaymentStatus);
        if (!result.Success)
        {
            return result.Message.Contains("not found", StringComparison.OrdinalIgnoreCase)
                ? NotFound(result)
                : BadRequest(result);
        }
        return Ok(result);
    }

    private int? GetAuthenticatedDoctorIdIfDoctorRole()
    {
        var role = User.FindFirstValue(ClaimTypes.Role);
        if (!string.Equals(role, UserRoles.Doctor, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(claim, out int doctorId) ? doctorId : -1;
    }

    private IActionResult MapFailureOrOk(ApiResponse<PaymentResponseDto> result)
    {
        if (result.Success)
        {
            return Ok(result);
        }

        if (result.Message.Contains("unavailable", StringComparison.OrdinalIgnoreCase) ||
            result.Message.Contains("OrderService failed", StringComparison.OrdinalIgnoreCase))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, result);
        }

        if (result.Message.Contains("does not exist", StringComparison.OrdinalIgnoreCase))
        {
            return NotFound(result);
        }

        if (result.Message.Contains("Access denied", StringComparison.OrdinalIgnoreCase))
        {
            return StatusCode(StatusCodes.Status403Forbidden, result);
        }

        return BadRequest(result);
    }
}
