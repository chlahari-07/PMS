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
    [ProducesResponseType(typeof(CartResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AddToCart([FromBody] AddToCartDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(new { message = "Validation error", errors });
        }

        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(new { message = "Doctor ID could not be identified from authentication token." });
        }

        var (data, statusCode, errorMessage, validationErrors) = await _orderService.AddToCartAsync(doctorId, dto);
        return data != null ? Ok(data) : BuildErrorResult(statusCode, errorMessage, validationErrors);
    }

    /// <summary>
    /// Retrieve the logged-in doctor's cart (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpGet("cart")]
    [ProducesResponseType(typeof(CartResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetCart()
    {
        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(new { message = "Unauthorized doctor token." });
        }

        var (data, statusCode, errorMessage, errors) = await _orderService.GetCartAsync(doctorId);
        return data != null ? Ok(data) : BuildErrorResult(statusCode, errorMessage, errors);
    }

    /// <summary>
    /// Update the quantity of an existing item in the logged-in doctor's cart (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpPut("cart/{itemId:int}")]
    [ProducesResponseType(typeof(CartResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateCartItem(int itemId, [FromBody] UpdateCartItemDto dto)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(new { message = "Validation error", errors });
        }

        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(new { message = "Doctor ID could not be identified from authentication token." });
        }

        var (data, statusCode, errorMessage, validationErrors) = await _orderService.UpdateCartItemAsync(doctorId, itemId, dto);
        return data != null ? Ok(data) : BuildErrorResult(statusCode, errorMessage, validationErrors);
    }

    /// <summary>
    /// Remove a medicine from the logged-in doctor's cart (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpDelete("cart/{itemId:int}")]
    [ProducesResponseType(typeof(CartResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveCartItem(int itemId)
    {
        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(new { message = "Unauthorized doctor token." });
        }

        var (data, statusCode, errorMessage, errors) = await _orderService.RemoveCartItemAsync(doctorId, itemId);
        return data != null ? Ok(data) : BuildErrorResult(statusCode, errorMessage, errors);
    }

    /// <summary>
    /// Clear the logged-in doctor's cart (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpDelete("cart")]
    [ProducesResponseType(typeof(CartResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ClearCart()
    {
        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(new { message = "Unauthorized doctor token." });
        }

        var (data, statusCode, errorMessage, errors) = await _orderService.ClearCartAsync(doctorId);
        return data != null ? Ok(data) : BuildErrorResult(statusCode, errorMessage, errors);
    }

    /// <summary>
    /// Convert the logged-in doctor's cart into an actual Pending order (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpPost("checkout")]
    [ProducesResponseType(typeof(OrderResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Checkout()
    {
        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(new { message = "Doctor ID could not be identified from authentication token." });
        }

        var (data, statusCode, errorMessage, errors) = await _orderService.CheckoutAsync(doctorId);
        if (data == null)
        {
            return BuildErrorResult(statusCode, errorMessage, errors);
        }

        return CreatedAtAction(nameof(GetOrderById), new { orderId = data.OrderId }, data);
    }

    /// <summary>
    /// Retrieve the logged-in doctor's current unpaid Pending order (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpGet("current-pending")]
    [ProducesResponseType(typeof(OrderResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCurrentPendingOrder()
    {
        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(new { message = "Unauthorized doctor token." });
        }

        var (data, statusCode, errorMessage, errors) = await _orderService.GetCurrentPendingOrderAsync(doctorId);
        return data != null ? Ok(data) : BuildErrorResult(statusCode, errorMessage, errors);
    }

    /// <summary>
    /// Retrieve all orders belonging to the logged-in doctor (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpGet("my-orders")]
    [ProducesResponseType(typeof(IEnumerable<OrderResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyOrders()
    {
        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(new { message = "Unauthorized doctor token." });
        }

        var orders = await _orderService.GetMyOrdersAsync(doctorId);
        return Ok(orders);
    }

    /// <summary>
    /// Retrieve specific order details (Doctor owns order; Admin or internal service can view any)
    /// </summary>
    [InternalOrAuthenticatedAuthorize]
    [HttpGet("{orderId:int}")]
    [ProducesResponseType(typeof(OrderResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetOrderById(int orderId)
    {
        if (orderId <= 0) return BadRequest(new { message = "Order ID must be greater than zero." });
        var order = await _orderService.GetOrderByIdAsync(orderId);
        if (order == null) return NotFound(new { message = $"Order with ID {orderId} not found." });

        if (!InternalServiceAuthHelper.HasValidInternalKey(HttpContext))
        {
            var userRole = User.FindFirstValue(ClaimTypes.Role);
            int currentUserId = ExtractDoctorId();

            if (string.Equals(userRole, UserRoles.Doctor, StringComparison.OrdinalIgnoreCase) &&
                order.DoctorID != currentUserId)
            {
                return StatusCode(StatusCodes.Status403Forbidden,
                    new { message = "Access denied: You can only view orders placed by yourself." });
            }
        }

        return Ok(order);
    }

    /// <summary>
    /// Retrieve all orders for authorized administrators or internal services
    /// </summary>
    [InternalOrAdminAuthorize]
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<OrderResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAllOrders()
    {
        var orders = await _orderService.GetAllOrdersAsync();
        return Ok(orders);
    }

    /// <summary>
    /// Cancel the logged-in doctor's current unpaid Pending order (Doctor only)
    /// </summary>
    [Authorize(Roles = UserRoles.Doctor)]
    [HttpPut("current-pending/cancel")]
    [ProducesResponseType(typeof(OrderResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> CancelCurrentPendingOrder()
    {
        int doctorId = ExtractDoctorId();
        if (doctorId <= 0)
        {
            return Unauthorized(new { message = "Unauthorized doctor token." });
        }

        var (data, statusCode, errorMessage, errors) = await _orderService.CancelCurrentPendingOrderAsync(doctorId);
        return data != null ? Ok(data) : BuildErrorResult(statusCode, errorMessage, errors);
    }

    /// <summary>
    /// Check if order is valid (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("{orderId:int}/validate")]
    [ProducesResponseType(typeof(ValidateOrderResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ValidateOrder(int orderId)
    {
        if (orderId <= 0) return BadRequest(new { message = "Order ID must be greater than zero." });
        var result = await _orderService.ValidateOrderAsync(orderId);
        if (result == null) return NotFound(new { message = $"Order {orderId} does not exist." });
        return Ok(result);
    }

    /// <summary>
    /// Mark a Verified order as PickedUp (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpPut("{orderId:int}/pickup")]
    [ProducesResponseType(typeof(OrderResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkOrderAsPickedUp(int orderId)
    {
        var (data, statusCode, errorMessage, errors) = await _orderService.MarkOrderAsPickedUpAsync(orderId);
        return data != null ? Ok(data) : BuildErrorResult(statusCode, errorMessage, errors);
    }

    /// <summary>
    /// View all PickedUp orders (Admin only)
    /// </summary>
    [Authorize(Roles = UserRoles.Admin)]
    [HttpGet("picked-up")]
    [ProducesResponseType(typeof(IEnumerable<OrderResponseDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPickedUpOrders()
    {
        var orders = await _orderService.GetPickedUpOrdersAsync();
        return Ok(orders);
    }

    /// <summary>
    /// Internal backend-only endpoint to retrieve a doctor's current unpaid Pending order (PaymentService -> OrderService).
    /// Hidden from public Swagger UI and blocked for frontend JWT callers.
    /// </summary>
    [InternalOnlyAuthorize]
    [ApiExplorerSettings(IgnoreApi = true)]
    [HttpGet("internal/doctor/{doctorId:int}/current-pending")]
    public async Task<IActionResult> GetCurrentPendingOrderInternal(int doctorId)
    {
        var (data, statusCode, errorMessage, errors) = await _orderService.GetCurrentPendingOrderAsync(doctorId);
        return data != null ? Ok(data) : BuildErrorResult(statusCode, errorMessage, errors);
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
        var (data, statusCode, errorMessage, errors) = await _orderService.ConfirmPaymentAsync(orderId, dto?.TransactionReference);
        if (data != null)
        {
            return StatusCode(statusCode, data);
        }
        return BuildErrorResult(statusCode, errorMessage, errors);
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
        var (data, statusCode, errorMessage, errors) = await _orderService.SyncPaymentStatusAsync(orderId, dto);
        if (data != null)
        {
            return StatusCode(statusCode, data);
        }
        return BuildErrorResult(statusCode, errorMessage, errors);
    }

    private IActionResult BuildErrorResult(int statusCode, string? errorMessage, List<string>? errors)
    {
        object body = errors != null
            ? new { message = errorMessage, errors }
            : new { message = errorMessage };
        return StatusCode(statusCode, body);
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
