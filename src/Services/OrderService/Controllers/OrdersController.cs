using System.Security.Claims;
using Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrderService.DTOs;
using OrderService.Models;
using OrderService.Security;
using OrderService.Services;

namespace OrderService.Controllers;

[ApiController]
[Route("api/[controller]")]
public class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;

    public OrdersController(IOrderService orderService)
    {
        _orderService = orderService;
    }

    /// <summary>
    /// Add a medicine to the logged-in doctor's cart (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpPost("cart")]
    [ProducesResponseType(typeof(ApiResponse<CartResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AddToCart([FromBody] AddToCartDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(ApiResponse<CartResponseDto>.FailureResult("Validation error", errors));
        }

        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(ApiResponse<CartResponseDto>.FailureResult("Doctor ID could not be identified from authentication token."));
        }

        var result = await _orderService.AddToCartAsync(doctorId, dto);
        return StatusCode(result.StatusCode, result.Response);
    }

    /// <summary>
    /// Retrieve the logged-in doctor's cart (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpGet("cart")]
    [ProducesResponseType(typeof(ApiResponse<CartResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetCart()
    {
        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(ApiResponse<CartResponseDto>.FailureResult("Unauthorized doctor token."));
        }

        var result = await _orderService.GetCartAsync(doctorId);
        return StatusCode(result.StatusCode, result.Response);
    }

    /// <summary>
    /// Update the quantity of an existing item in the logged-in doctor's cart (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpPut("cart/{itemId:int}")]
    [ProducesResponseType(typeof(ApiResponse<CartResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateCartItem(int itemId, [FromBody] UpdateCartItemDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(ApiResponse<CartResponseDto>.FailureResult("Validation error", errors));
        }

        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(ApiResponse<CartResponseDto>.FailureResult("Doctor ID could not be identified from authentication token."));
        }

        var result = await _orderService.UpdateCartItemAsync(doctorId, itemId, dto);
        return StatusCode(result.StatusCode, result.Response);
    }

    /// <summary>
    /// Remove a medicine from the logged-in doctor's cart (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpDelete("cart/{itemId:int}")]
    [ProducesResponseType(typeof(ApiResponse<CartResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveCartItem(int itemId)
    {
        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(ApiResponse<CartResponseDto>.FailureResult("Unauthorized doctor token."));
        }

        var result = await _orderService.RemoveCartItemAsync(doctorId, itemId);
        return StatusCode(result.StatusCode, result.Response);
    }

    /// <summary>
    /// Clear the logged-in doctor's cart (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpDelete("cart")]
    [ProducesResponseType(typeof(ApiResponse<CartResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ClearCart()
    {
        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(ApiResponse<CartResponseDto>.FailureResult("Unauthorized doctor token."));
        }

        var result = await _orderService.ClearCartAsync(doctorId);
        return StatusCode(result.StatusCode, result.Response);
    }

    /// <summary>
    /// Convert the logged-in doctor's cart into an actual Pending order (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpPost("checkout")]
    [ProducesResponseType(typeof(ApiResponse<OrderResponseDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Checkout()
    {
        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(ApiResponse<OrderResponseDto>.FailureResult("Doctor ID could not be identified from authentication token."));
        }

        var result = await _orderService.CheckoutAsync(doctorId);
        if (!result.Response.Success || result.Response.Data == null)
        {
            return StatusCode(result.StatusCode, result.Response);
        }

        return CreatedAtAction(nameof(GetOrderById), new { orderId = result.Response.Data.OrderId }, result.Response);
    }

    /// <summary>
    /// Retrieve all orders belonging to the logged-in doctor (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpGet("my-orders")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<OrderResponseDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyOrders()
    {
        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(ApiResponse<IEnumerable<OrderResponseDto>>.FailureResult("Unauthorized doctor token."));
        }

        var result = await _orderService.GetMyOrdersAsync(doctorId);
        return Ok(result);
    }

    /// <summary>
    /// Retrieve specific order details (Doctor owns order; Admin or internal service can view any)
    /// </summary>
    [InternalOrAuthenticatedAuthorize]
    [HttpGet("{orderId:int}")]
    [ProducesResponseType(typeof(ApiResponse<OrderResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetOrderById(int orderId)
    {
        var result = await _orderService.GetOrderByIdAsync(orderId);
        if (!result.Success || result.Data == null) return NotFound(result);

        if (!InternalServiceAuthHelper.HasValidInternalKey(HttpContext))
        {
            var userRole = User.FindFirstValue(ClaimTypes.Role);
            int currentUserId = ExtractDoctorId();

            if (string.Equals(userRole, UserRoles.Doctor, StringComparison.OrdinalIgnoreCase) &&
                result.Data.DoctorID != currentUserId)
            {
                return StatusCode(StatusCodes.Status403Forbidden,
                    ApiResponse<OrderResponseDto>.FailureResult("Access denied: You can only view orders placed by yourself."));
            }
        }

        return Ok(result);
    }

    /// <summary>
    /// Retrieve all orders for authorized administrators or internal services
    /// </summary>
    [InternalOrAdminAuthorize]
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<OrderResponseDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAllOrders()
    {
        var result = await _orderService.GetAllOrdersAsync();
        return Ok(result);
    }

    /// <summary>
    /// Cancel an eligible Pending order (Owning Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpPut("{orderId:int}/cancel")]
    [ProducesResponseType(typeof(ApiResponse<OrderResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> CancelOrder(int orderId)
    {
        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(ApiResponse<OrderResponseDto>.FailureResult("Unauthorized doctor token."));
        }

        var result = await _orderService.CancelOrderAsync(orderId, doctorId);
        return StatusCode(result.StatusCode, result.Response);
    }

    /// <summary>
    /// Check if order is valid (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("{orderId:int}/validate")]
    [ProducesResponseType(typeof(ApiResponse<ValidateOrderResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ValidateOrder(int orderId)
    {
        var result = await _orderService.ValidateOrderAsync(orderId);
        if (!result.Success) return NotFound(result);
        return Ok(result);
    }

    /// <summary>
    /// Mark a Verified order as PickedUp (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPut("{orderId:int}/pickup")]
    [ProducesResponseType(typeof(ApiResponse<OrderResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkOrderAsPickedUp(int orderId)
    {
        var result = await _orderService.MarkOrderAsPickedUpAsync(orderId);
        return StatusCode(result.StatusCode, result.Response);
    }

    /// <summary>
    /// View all PickedUp orders (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("picked-up")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<OrderResponseDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPickedUpOrders()
    {
        var result = await _orderService.GetPickedUpOrdersAsync();
        return Ok(result);
    }

    /// <summary>
    /// Internal backend-only payment confirmation endpoint (PaymentService -> OrderService).
    /// Hidden from public Swagger UI and blocked for frontend JWT callers.
    /// </summary>
    [InternalOnlyAuthorize]
    [ApiExplorerSettings(IgnoreApi = true)]
    [HttpPut("{orderId:int}/confirm-payment")]
    public async Task<IActionResult> ConfirmPaymentInternal(int orderId, [FromBody] InternalPaymentStatusUpdateDto? dto)
    {
        var result = await _orderService.ConfirmPaymentAsync(orderId, dto?.TransactionReference);
        return StatusCode(result.StatusCode, result.Response);
    }

    /// <summary>
    /// Internal backend-only payment status sync endpoint (Failed / Retry Pending / Cancelled).
    /// Hidden from public Swagger UI and blocked for frontend JWT callers.
    /// </summary>
    [InternalOnlyAuthorize]
    [ApiExplorerSettings(IgnoreApi = true)]
    [HttpPut("{orderId:int}/payment-status")]
    public async Task<IActionResult> SyncPaymentStatusInternal(int orderId, [FromBody] InternalPaymentStatusUpdateDto dto)
    {
        var result = await _orderService.SyncPaymentStatusAsync(orderId, dto);
        return StatusCode(result.StatusCode, result.Response);
    }

    private int ExtractDoctorId()
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!string.IsNullOrEmpty(userIdClaim) && int.TryParse(userIdClaim, out int parsedId))
        {
            return parsedId;
        }
        return 0;
    }
}
