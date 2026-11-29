using System.Collections.Concurrent;
using Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OrderService.DTOs;
using OrderService.Models;
using OrderService.Repositories;

namespace OrderService.Services;

public record OrderOperationResult<T>(ApiResponse<T> Response, int StatusCode);

public interface IOrderService
{
    Task<OrderOperationResult<CartResponseDto>> AddToCartAsync(int doctorId, AddToCartDto dto);
    Task<OrderOperationResult<CartResponseDto>> GetCartAsync(int doctorId);
    Task<OrderOperationResult<CartResponseDto>> UpdateCartItemAsync(int doctorId, int itemId, UpdateCartItemDto dto);
    Task<OrderOperationResult<CartResponseDto>> RemoveCartItemAsync(int doctorId, int itemId);
    Task<OrderOperationResult<CartResponseDto>> ClearCartAsync(int doctorId);

    Task<OrderOperationResult<OrderResponseDto>> CheckoutAsync(int doctorId);
    Task<ApiResponse<IEnumerable<OrderResponseDto>>> GetMyOrdersAsync(int doctorId);
    Task<ApiResponse<IEnumerable<OrderResponseDto>>> GetAllOrdersAsync();
    Task<ApiResponse<OrderResponseDto>> GetOrderByIdAsync(int orderId);

    Task<OrderOperationResult<OrderResponseDto>> CancelOrderAsync(int orderId, int doctorId);
    Task<OrderOperationResult<OrderResponseDto>> MarkOrderAsPickedUpAsync(int orderId);
    Task<ApiResponse<IEnumerable<OrderResponseDto>>> GetPickedUpOrdersAsync();
    Task<ApiResponse<ValidateOrderResultDto>> ValidateOrderAsync(int orderId);

    Task<OrderOperationResult<OrderPaymentSyncResultDto>> ConfirmPaymentAsync(int orderId, string? transactionReference);
    Task<OrderOperationResult<OrderPaymentSyncResultDto>> SyncPaymentStatusAsync(int orderId, InternalPaymentStatusUpdateDto dto);
}

public class OrderServiceClass : IOrderService
{
    private readonly IOrderRepository _orderRepository;
    private readonly IInventoryServiceClient _inventoryClient;
    private readonly IPaymentServiceClient _paymentClient;
    private readonly ILogger<OrderServiceClass> _logger;
    private static readonly ConcurrentDictionary<int, SemaphoreSlim> _orderLocks = new();
    private static readonly ConcurrentDictionary<int, SemaphoreSlim> _cartLocks = new();

    public OrderServiceClass(
        IOrderRepository orderRepository,
        IInventoryServiceClient inventoryClient,
        IPaymentServiceClient paymentClient,
        ILogger<OrderServiceClass> logger)
    {
        _orderRepository = orderRepository;
        _inventoryClient = inventoryClient;
        _paymentClient = paymentClient;
        _logger = logger;
    }

    public async Task<OrderOperationResult<CartResponseDto>> AddToCartAsync(int doctorId, AddToCartDto dto)
    {
        if (dto.DrugId <= 0 || dto.Quantity <= 0)
        {
            return Failure<CartResponseDto>(400, "DrugId and Quantity must both be strictly greater than zero.");
        }

        var cartLock = _cartLocks.GetOrAdd(doctorId, _ => new SemaphoreSlim(1, 1));
        await cartLock.WaitAsync();
        try
        {
            var cart = await _orderRepository.GetCartByDoctorIdAsync(doctorId);
            int existingQuantity = cart?.OrderItems.FirstOrDefault(i => i.DrugId == dto.DrugId)?.Quantity ?? 0;
            int totalDesiredQuantity = existingQuantity + dto.Quantity;

            var (drug, errorStatus, errorMsg) = await ValidateDrugForQuantityAsync(dto.DrugId, totalDesiredQuantity);
            if (drug == null)
            {
                return Failure<CartResponseDto>(errorStatus, errorMsg!);
            }

            if (cart == null)
            {
                cart = new Order
                {
                    DoctorID = doctorId,
                    OrderDate = DateTime.UtcNow,
                    TotalAmount = dto.Quantity * drug.Price,
                    OrderStatus = OrderStatuses.Cart,
                    PaymentStatus = PaymentStatuses.Pending,
                    StockRestored = false,
                    OrderItems = new List<OrderItem>
                    {
                        new()
                        {
                            DrugId = drug.DrugId,
                            DrugName = drug.DrugName,
                            Quantity = dto.Quantity,
                            UnitPrice = drug.Price,
                            UnitCost = drug.LatestPurchasePrice
                        }
                    }
                };
                await _orderRepository.CreateOrderAsync(cart);
                return Success(MapCartToDto(cart), "Medicine added to cart.");
            }

            var existingItem = cart.OrderItems.FirstOrDefault(i => i.DrugId == dto.DrugId);
            if (existingItem != null)
            {
                existingItem.Quantity = totalDesiredQuantity;
                existingItem.DrugName = drug.DrugName;
                existingItem.UnitPrice = drug.Price;
                existingItem.UnitCost = drug.LatestPurchasePrice;
            }
            else
            {
                cart.OrderItems.Add(new OrderItem
                {
                    OrderId = cart.OrderId,
                    DrugId = drug.DrugId,
                    DrugName = drug.DrugName,
                    Quantity = dto.Quantity,
                    UnitPrice = drug.Price,
                    UnitCost = drug.LatestPurchasePrice
                });
            }

            cart.OrderDate = DateTime.UtcNow;
            cart.TotalAmount = cart.OrderItems.Sum(i => i.Quantity * i.UnitPrice);
            await _orderRepository.UpdateOrderAsync(cart);
            return Success(MapCartToDto(cart), existingItem != null ? "Cart item quantity updated." : "Medicine added to cart.");
        }
        finally
        {
            cartLock.Release();
        }
    }

    public async Task<OrderOperationResult<CartResponseDto>> GetCartAsync(int doctorId)
    {
        var cart = await _orderRepository.GetCartByDoctorIdAsync(doctorId);
        if (cart == null)
        {
            return Success(new CartResponseDto
            {
                CartId = 0,
                DoctorId = doctorId,
                UpdatedAt = DateTime.UtcNow,
                TotalAmount = 0m,
                Items = new List<CartItemResponseDto>()
            }, "Cart is currently empty.");
        }

        return Success(MapCartToDto(cart), "Doctor cart retrieved successfully.");
    }

    public async Task<OrderOperationResult<CartResponseDto>> UpdateCartItemAsync(int doctorId, int itemId, UpdateCartItemDto dto)
    {
        if (dto.Quantity <= 0)
        {
            return Failure<CartResponseDto>(400, "Quantity must be greater than zero.");
        }

        var existingCartItem = await _orderRepository.GetCartItemByIdAsync(itemId);
        if (existingCartItem == null || existingCartItem.Order == null)
        {
            return Failure<CartResponseDto>(404, $"Cart item with ID {itemId} was not found.");
        }

        if (existingCartItem.Order.DoctorID != doctorId)
        {
            return Failure<CartResponseDto>(403, "Access denied: You can only update items in your own cart.");
        }

        var cartLock = _cartLocks.GetOrAdd(doctorId, _ => new SemaphoreSlim(1, 1));
        await cartLock.WaitAsync();
        try
        {
            var cart = await _orderRepository.GetCartByDoctorIdAsync(doctorId);
            var item = cart?.OrderItems.FirstOrDefault(i => i.OrderItemId == itemId);
            if (cart == null || item == null)
            {
                return Failure<CartResponseDto>(404, $"Cart item with ID {itemId} was not found.");
            }

            item.Quantity = dto.Quantity;
            cart.OrderDate = DateTime.UtcNow;
            cart.TotalAmount = cart.OrderItems.Sum(i => i.Quantity * i.UnitPrice);
            await _orderRepository.UpdateOrderAsync(cart);

            return Success(MapCartToDto(cart), "Cart item quantity updated successfully.");
        }
        finally
        {
            cartLock.Release();
        }
    }

    public async Task<OrderOperationResult<CartResponseDto>> RemoveCartItemAsync(int doctorId, int itemId)
    {
        var cartLock = _cartLocks.GetOrAdd(doctorId, _ => new SemaphoreSlim(1, 1));
        await cartLock.WaitAsync();
        try
        {
            var cart = await _orderRepository.GetCartByDoctorIdAsync(doctorId);
            var item = cart?.OrderItems.FirstOrDefault(i => i.OrderItemId == itemId);
            if (cart == null || item == null)
            {
                return Failure<CartResponseDto>(404, $"Cart item with ID {itemId} was not found in your cart.");
            }

            cart.OrderItems.Remove(item);
            await _orderRepository.DeleteOrderItemsAsync(new[] { item });
            cart.OrderDate = DateTime.UtcNow;
            cart.TotalAmount = cart.OrderItems.Sum(i => i.Quantity * i.UnitPrice);
            await _orderRepository.UpdateOrderAsync(cart);

            return Success(MapCartToDto(cart), "Medicine removed from cart.");
        }
        finally
        {
            cartLock.Release();
        }
    }

    public async Task<OrderOperationResult<CartResponseDto>> ClearCartAsync(int doctorId)
    {
        var cartLock = _cartLocks.GetOrAdd(doctorId, _ => new SemaphoreSlim(1, 1));
        await cartLock.WaitAsync();
        try
        {
            var cart = await _orderRepository.GetCartByDoctorIdAsync(doctorId);
            if (cart != null && cart.OrderItems.Any())
            {
                var itemsToDelete = cart.OrderItems.ToList();
                cart.OrderItems.Clear();
                await _orderRepository.DeleteOrderItemsAsync(itemsToDelete);
                cart.OrderDate = DateTime.UtcNow;
                cart.TotalAmount = 0m;
                await _orderRepository.UpdateOrderAsync(cart);
            }

            return Success(cart != null
                ? MapCartToDto(cart)
                : new CartResponseDto { DoctorId = doctorId, UpdatedAt = DateTime.UtcNow },
                "Doctor cart cleared successfully.");
        }
        finally
        {
            cartLock.Release();
        }
    }

    public async Task<OrderOperationResult<OrderResponseDto>> CheckoutAsync(int doctorId)
    {
        var cartLock = _cartLocks.GetOrAdd(doctorId, _ => new SemaphoreSlim(1, 1));
        await cartLock.WaitAsync();
        try
        {
            var cart = await _orderRepository.GetCartByDoctorIdAsync(doctorId);
            if (cart == null || !cart.OrderItems.Any())
            {
                return Failure<OrderResponseDto>(400, "Cannot checkout with an empty cart. Please add medicines to your cart first.");
            }

            var groupedItems = cart.OrderItems
                .GroupBy(i => i.DrugId)
                .Select(g => new { DrugId = g.Key, Quantity = g.Sum(x => x.Quantity) })
                .ToList();

            var validatedOrderItems = new List<OrderItem>();
            foreach (var item in groupedItems)
            {
                var (drug, errorStatus, errorMsg) = await ValidateDrugForQuantityAsync(item.DrugId, item.Quantity);
                if (drug == null)
                {
                    return Failure<OrderResponseDto>(errorStatus, errorMsg!);
                }

                validatedOrderItems.Add(new OrderItem
                {
                    DrugId = drug.DrugId,
                    DrugName = drug.DrugName,
                    Quantity = item.Quantity,
                    UnitPrice = drug.Price,
                    UnitCost = null,
                    TotalCost = null
                });
            }

            decimal totalAmount = validatedOrderItems.Sum(i => i.Quantity * i.UnitPrice);
            if (totalAmount <= 0)
            {
                return Failure<OrderResponseDto>(400, "Calculated order total must be greater than zero.");
            }

            var stockDeductRequest = new InterServiceDeductStockRequest
            {
                OrderId = cart.OrderId,
                Items = validatedOrderItems.Select(i => new InterServiceDeductStockItem
                {
                    DrugId = i.DrugId,
                    Quantity = i.Quantity
                }).ToList()
            };

            var deductResult = await _inventoryClient.DeductStockWithCostsAsync(stockDeductRequest);
            if (!deductResult.Success)
            {
                return Failure<OrderResponseDto>(400,
                    "Checkout failed: inventory stock deduction failed or medicine is out of stock/expired.",
                    new List<string> { "InventoryService rejected stock deduction." });
            }

            var costByDrugId = deductResult.DrugCosts.ToDictionary(c => c.DrugId);
            foreach (var item in validatedOrderItems)
            {
                if (costByDrugId.TryGetValue(item.DrugId, out var costInfo) && !costInfo.HasUnknownCost && costInfo.TotalCost.HasValue)
                {
                    item.TotalCost = Math.Round(costInfo.TotalCost.Value, 2, MidpointRounding.AwayFromZero);
                    item.UnitCost = costInfo.UnitCost.HasValue
                        ? Math.Round(costInfo.UnitCost.Value, 2, MidpointRounding.AwayFromZero)
                        : (item.Quantity > 0 ? Math.Round(item.TotalCost.Value / item.Quantity, 2, MidpointRounding.AwayFromZero) : null);
                }
            }

            try
            {
                await _orderRepository.ExecuteInTransactionAsync(async () =>
                {
                    var itemsByDrugId = validatedOrderItems.ToDictionary(v => v.DrugId);
                    var itemsToDelete = new List<OrderItem>();
                    var seenDrugIds = new HashSet<int>();

                    foreach (var existingItem in cart.OrderItems.ToList())
                    {
                        if (seenDrugIds.Add(existingItem.DrugId) && itemsByDrugId.TryGetValue(existingItem.DrugId, out var validated))
                        {
                            existingItem.DrugName = validated.DrugName;
                            existingItem.Quantity = validated.Quantity;
                            existingItem.UnitPrice = validated.UnitPrice;
                            existingItem.UnitCost = validated.UnitCost;
                            existingItem.TotalCost = validated.TotalCost;
                        }
                        else
                        {
                            cart.OrderItems.Remove(existingItem);
                            itemsToDelete.Add(existingItem);
                        }
                    }

                    if (itemsToDelete.Any())
                    {
                        await _orderRepository.DeleteOrderItemsAsync(itemsToDelete);
                    }

                    cart.OrderDate = DateTime.UtcNow;
                    cart.TotalAmount = totalAmount;
                    cart.OrderStatus = OrderStatuses.Pending;
                    cart.PaymentStatus = PaymentStatuses.Pending;
                    cart.StockRestored = false;

                    await _orderRepository.UpdateOrderAsync(cart);
                });

                return new OrderOperationResult<OrderResponseDto>(
                    ApiResponse<OrderResponseDto>.SuccessResult(MapToDto(cart), "Checkout completed and order created successfully."),
                    201);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Order creation failed after stock deduction during checkout for OrderId {OrderId}, DoctorId {DoctorId}. Releasing deducted stock.", cart.OrderId, doctorId);
                var compensated = await _inventoryClient.ReleaseStockAsync(stockDeductRequest);
                if (!compensated)
                {
                    _logger.LogCritical("COMPENSATION FAILED: Could not release deducted stock in InventoryService for OrderId {OrderId} after OrderService persistence failure.", cart.OrderId);
                }
                throw;
            }
        }
        finally
        {
            cartLock.Release();
        }
    }

    public async Task<ApiResponse<IEnumerable<OrderResponseDto>>> GetMyOrdersAsync(int doctorId)
    {
        var orders = await _orderRepository.GetOrdersByDoctorIdAsync(doctorId);
        var dtos = orders.Select(MapToDto);
        return ApiResponse<IEnumerable<OrderResponseDto>>.SuccessResult(dtos, "Orders retrieved successfully.");
    }

    public async Task<ApiResponse<IEnumerable<OrderResponseDto>>> GetAllOrdersAsync()
    {
        var orders = await _orderRepository.GetAllOrdersAsync();
        var dtos = orders.Select(MapToDto);
        return ApiResponse<IEnumerable<OrderResponseDto>>.SuccessResult(dtos, "All orders retrieved successfully.");
    }

    public async Task<ApiResponse<OrderResponseDto>> GetOrderByIdAsync(int orderId)
    {
        var order = await _orderRepository.GetOrderByIdAsync(orderId);
        if (order == null)
        {
            return ApiResponse<OrderResponseDto>.FailureResult($"Order with ID {orderId} not found.");
        }
        return ApiResponse<OrderResponseDto>.SuccessResult(MapToDto(order));
    }

    public async Task<OrderOperationResult<OrderResponseDto>> CancelOrderAsync(int orderId, int doctorId)
    {
        var orderLock = _orderLocks.GetOrAdd(orderId, _ => new SemaphoreSlim(1, 1));
        await orderLock.WaitAsync();
        try
        {
            var order = await _orderRepository.GetOrderByIdAsync(orderId);
            if (order == null)
            {
                return Failure<OrderResponseDto>(404, $"Order with ID {orderId} not found.");
            }

            if (order.DoctorID != doctorId)
            {
                return Failure<OrderResponseDto>(403, "Access denied: You can only cancel your own orders.");
            }

            if (string.Equals(order.OrderStatus, OrderStatuses.Cancelled, StringComparison.OrdinalIgnoreCase))
            {
                return Failure<OrderResponseDto>(409, "Order has already been cancelled.");
            }

            if (string.Equals(order.OrderStatus, OrderStatuses.Verified, StringComparison.OrdinalIgnoreCase))
            {
                return Failure<OrderResponseDto>(409, "Cannot cancel an order that has already been verified.");
            }

            if (string.Equals(order.OrderStatus, OrderStatuses.PickedUp, StringComparison.OrdinalIgnoreCase))
            {
                return Failure<OrderResponseDto>(409, "Cannot cancel an order that has already been picked up.");
            }

            if (!string.Equals(order.OrderStatus, OrderStatuses.Pending, StringComparison.OrdinalIgnoreCase))
            {
                return Failure<OrderResponseDto>(400, $"Only Pending orders can be cancelled. Current OrderStatus: '{order.OrderStatus}'.");
            }

            if (string.Equals(order.PaymentStatus, PaymentStatuses.Successful, StringComparison.OrdinalIgnoreCase))
            {
                return Failure<OrderResponseDto>(409, "Cannot cancel an order whose payment has already been completed successfully.");
            }

            // Safely invalidate/cancel any active or failed payment attempt in PaymentService
            var paymentCancelResult = await _paymentClient.CancelOrderPaymentsAsync(orderId);
            if (!paymentCancelResult.IsSuccess)
            {
                if (paymentCancelResult.IsAlreadyPaidConflict)
                {
                    return Failure<OrderResponseDto>(409, paymentCancelResult.ErrorMessage ?? "Payment has already succeeded; order cannot be cancelled.");
                }

                int status = paymentCancelResult.IsServiceUnavailable ? 503 : 400;
                return Failure<OrderResponseDto>(status,
                    paymentCancelResult.ErrorMessage ?? "Unable to cancel order because active payment attempts could not be cancelled.");
            }

            // Restore deducted stock exactly once
            if (!order.StockRestored && order.OrderItems.Any())
            {
                var aggregatedReleaseItems = order.OrderItems
                    .GroupBy(oi => oi.DrugId)
                    .Select(g => new InterServiceDeductStockItem
                    {
                        DrugId = g.Key,
                        Quantity = g.Sum(x => x.Quantity)
                    })
                    .ToList();

                var releaseRequest = new InterServiceDeductStockRequest
                {
                    OrderId = order.OrderId,
                    Items = aggregatedReleaseItems
                };
                var restored = await _inventoryClient.ReleaseStockAsync(releaseRequest);
                if (!restored)
                {
                    return Failure<OrderResponseDto>(503,
                        "Cannot cancel order. Stock restoration to InventoryService failed.",
                        new List<string> { "InventoryService was unable to restore reserved drug quantities." });
                }

                order.StockRestored = true;
            }

            order.OrderStatus = OrderStatuses.Cancelled;
            order.PaymentStatus = PaymentStatuses.Cancelled;

            try
            {
                await _orderRepository.UpdateOrderAsync(order);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Failure<OrderResponseDto>(409, "Order was modified concurrently. Please refresh and try again.");
            }

            return Success(MapToDto(order), "Order cancelled successfully, active payment attempts invalidated, and stock restored to inventory.");
        }
        finally
        {
            orderLock.Release();
        }
    }

    public async Task<OrderOperationResult<OrderPaymentSyncResultDto>> ConfirmPaymentAsync(int orderId, string? transactionReference)
    {
        var orderLock = _orderLocks.GetOrAdd(orderId, _ => new SemaphoreSlim(1, 1));
        await orderLock.WaitAsync();
        try
        {
            var order = await _orderRepository.GetOrderByIdAsync(orderId);
            if (order == null)
            {
                return Failure<OrderPaymentSyncResultDto>(404, $"Order with ID {orderId} not found.");
            }

            // Late payment confirmation after cancellation must NEVER reactivate the order
            if (string.Equals(order.OrderStatus, OrderStatuses.Cancelled, StringComparison.OrdinalIgnoreCase))
            {
                return new OrderOperationResult<OrderPaymentSyncResultDto>(
                    new ApiResponse<OrderPaymentSyncResultDto>
                    {
                        Success = false,
                        Message = $"Order {orderId} is already Cancelled and cannot be verified.",
                        Data = new OrderPaymentSyncResultDto
                        {
                            OrderId = order.OrderId,
                            OrderStatus = order.OrderStatus,
                            PaymentStatus = order.PaymentStatus,
                            WasCancelled = true,
                            Message = "Order is cancelled; late payment must be reversed/refunded."
                        }
                    },
                    409);
            }

            // Idempotent payment confirmation
            if ((string.Equals(order.OrderStatus, OrderStatuses.Verified, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(order.OrderStatus, OrderStatuses.PickedUp, StringComparison.OrdinalIgnoreCase)) &&
                string.Equals(order.PaymentStatus, PaymentStatuses.Successful, StringComparison.OrdinalIgnoreCase))
            {
                return Success(new OrderPaymentSyncResultDto
                {
                    OrderId = order.OrderId,
                    OrderStatus = order.OrderStatus,
                    PaymentStatus = order.PaymentStatus,
                    WasCancelled = false,
                    Message = "Order payment was already confirmed (idempotent)."
                }, "Order already verified.");
            }

            if (!string.Equals(order.OrderStatus, OrderStatuses.Pending, StringComparison.OrdinalIgnoreCase))
            {
                return Failure<OrderPaymentSyncResultDto>(400,
                    $"Only Pending orders can be verified by payment confirmation. Current OrderStatus: '{order.OrderStatus}'.");
            }

            order.OrderStatus = OrderStatuses.Verified;
            order.PaymentStatus = PaymentStatuses.Successful;

            try
            {
                await _orderRepository.UpdateOrderAsync(order);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Failure<OrderPaymentSyncResultDto>(409, "Concurrent order state update detected while confirming payment.");
            }

            _logger.LogInformation("Order {OrderId} verified via backend payment confirmation (Txn: {TxnRef}).",
                orderId, transactionReference ?? "N/A");

            return Success(new OrderPaymentSyncResultDto
            {
                OrderId = order.OrderId,
                OrderStatus = order.OrderStatus,
                PaymentStatus = order.PaymentStatus,
                WasCancelled = false,
                Message = "Order verified and payment status updated to Successful."
            }, "Order verified successfully.");
        }
        finally
        {
            orderLock.Release();
        }
    }

    public async Task<OrderOperationResult<OrderPaymentSyncResultDto>> SyncPaymentStatusAsync(int orderId, InternalPaymentStatusUpdateDto dto)
    {
        if (!string.Equals(dto.PaymentStatus, PaymentStatuses.Pending, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(dto.PaymentStatus, PaymentStatuses.Failed, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(dto.PaymentStatus, PaymentStatuses.Cancelled, StringComparison.OrdinalIgnoreCase))
        {
            return Failure<OrderPaymentSyncResultDto>(400,
                "SyncPaymentStatus only supports Pending (retry), Failed, or Cancelled. Use confirm-payment for Successful payments.");
        }

        var orderLock = _orderLocks.GetOrAdd(orderId, _ => new SemaphoreSlim(1, 1));
        await orderLock.WaitAsync();
        try
        {
            var order = await _orderRepository.GetOrderByIdAsync(orderId);
            if (order == null)
            {
                return Failure<OrderPaymentSyncResultDto>(404, $"Order with ID {orderId} not found.");
            }

            if (string.Equals(order.OrderStatus, OrderStatuses.Cancelled, StringComparison.OrdinalIgnoreCase))
            {
                return new OrderOperationResult<OrderPaymentSyncResultDto>(
                    new ApiResponse<OrderPaymentSyncResultDto>
                    {
                        Success = false,
                        Message = $"Order {orderId} is already Cancelled.",
                        Data = new OrderPaymentSyncResultDto
                        {
                            OrderId = order.OrderId,
                            OrderStatus = order.OrderStatus,
                            PaymentStatus = order.PaymentStatus,
                            WasCancelled = true,
                            Message = "Order is cancelled."
                        }
                    },
                    409);
            }

            if (string.Equals(order.OrderStatus, OrderStatuses.Verified, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(order.OrderStatus, OrderStatuses.PickedUp, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(order.PaymentStatus, PaymentStatuses.Successful, StringComparison.OrdinalIgnoreCase))
            {
                return Failure<OrderPaymentSyncResultDto>(409,
                    $"Cannot change PaymentStatus to '{dto.PaymentStatus}' because order {orderId} is already paid/verified.");
            }

            string normalized = dto.PaymentStatus.Equals(PaymentStatuses.Failed, StringComparison.OrdinalIgnoreCase)
                ? PaymentStatuses.Failed
                : dto.PaymentStatus.Equals(PaymentStatuses.Cancelled, StringComparison.OrdinalIgnoreCase)
                    ? PaymentStatuses.Cancelled
                    : PaymentStatuses.Pending;

            order.PaymentStatus = normalized;
            await _orderRepository.UpdateOrderAsync(order);

            return Success(new OrderPaymentSyncResultDto
            {
                OrderId = order.OrderId,
                OrderStatus = order.OrderStatus,
                PaymentStatus = order.PaymentStatus,
                WasCancelled = false,
                Message = $"Order PaymentStatus synchronized to {normalized}."
            }, $"Order PaymentStatus updated to {normalized}.");
        }
        finally
        {
            orderLock.Release();
        }
    }

    public async Task<OrderOperationResult<OrderResponseDto>> MarkOrderAsPickedUpAsync(int orderId)
    {
        var orderLock = _orderLocks.GetOrAdd(orderId, _ => new SemaphoreSlim(1, 1));
        await orderLock.WaitAsync();
        try
        {
            var order = await _orderRepository.GetOrderByIdAsync(orderId);
            if (order == null)
            {
                return Failure<OrderResponseDto>(404, $"Order with ID {orderId} not found.");
            }

            if (!string.Equals(order.OrderStatus, OrderStatuses.Verified, StringComparison.OrdinalIgnoreCase))
            {
                return Failure<OrderResponseDto>(400,
                    $"Order must be Verified before marking as PickedUp. Current OrderStatus: '{order.OrderStatus}'.");
            }

            order.OrderStatus = OrderStatuses.PickedUp;
            await _orderRepository.UpdateOrderAsync(order);

            return Success(MapToDto(order), "Order moved to PickedUp section.");
        }
        finally
        {
            orderLock.Release();
        }
    }

    public async Task<ApiResponse<IEnumerable<OrderResponseDto>>> GetPickedUpOrdersAsync()
    {
        var orders = await _orderRepository.GetOrdersByStatusAsync(OrderStatuses.PickedUp);
        var dtos = orders.Select(MapToDto);
        return ApiResponse<IEnumerable<OrderResponseDto>>.SuccessResult(dtos, "Picked up orders retrieved successfully.");
    }

    public async Task<ApiResponse<ValidateOrderResultDto>> ValidateOrderAsync(int orderId)
    {
        var order = await _orderRepository.GetOrderByIdAsync(orderId);
        if (order == null)
        {
            return ApiResponse<ValidateOrderResultDto>.FailureResult($"Order {orderId} does not exist.");
        }

        bool hasItems = order.OrderItems.Any();
        bool hasValidAmount = order.TotalAmount > 0;
        bool hasValidDoctor = order.DoctorID > 0;
        bool isPending = string.Equals(order.OrderStatus, OrderStatuses.Pending, StringComparison.OrdinalIgnoreCase);
        bool isValid = hasItems && hasValidAmount && hasValidDoctor && isPending;

        var result = new ValidateOrderResultDto
        {
            OrderId = order.OrderId,
            IsValid = isValid,
            CurrentStatus = order.OrderStatus,
            PaymentStatus = order.PaymentStatus,
            TotalAmount = order.TotalAmount,
            ItemCount = order.OrderItems.Count,
            Message = isValid
                ? "Order is valid and awaiting payment verification."
                : $"Order cannot be processed. OrderStatus is '{order.OrderStatus}', PaymentStatus is '{order.PaymentStatus}', items: {order.OrderItems.Count}, total: {order.TotalAmount:F2}."
        };

        return ApiResponse<ValidateOrderResultDto>.SuccessResult(result, result.Message);
    }

    private async Task<(DrugValidationDto? Drug, int StatusCode, string? ErrorMessage)> ValidateDrugForQuantityAsync(int drugId, int requiredQuantity)
    {
        var drug = await _inventoryClient.GetDrugDetailsAsync(drugId);
        if (drug == null)
        {
            return (null, 404, $"Drug with ID {drugId} was not found in Inventory.");
        }

        if (drug.ExpiryDate <= DateTime.UtcNow)
        {
            return (null, 400, $"Drug '{drug.DrugName}' has expired ({drug.ExpiryDate:yyyy-MM-dd}) and cannot be ordered.");
        }

        if (!drug.IsAvailable || drug.Quantity < requiredQuantity)
        {
            return (null, 400, $"Insufficient stock for '{drug.DrugName}'. Requested: {requiredQuantity}, Available: {drug.Quantity}.");
        }

        return (drug, 200, null);
    }

    private static OrderOperationResult<T> Success<T>(T data, string message) =>
        new(ApiResponse<T>.SuccessResult(data, message), 200);

    private static OrderOperationResult<T> Failure<T>(int statusCode, string message, List<string>? errors = null) =>
        new(ApiResponse<T>.FailureResult(message, errors), statusCode);

    private static CartResponseDto MapCartToDto(Order cart)
    {
        var items = cart.OrderItems.Select(oi => new CartItemResponseDto
        {
            CartItemId = oi.OrderItemId,
            CartId = oi.OrderId,
            DrugId = oi.DrugId,
            DrugName = oi.DrugName,
            Quantity = oi.Quantity,
            UnitPrice = oi.UnitPrice
        }).ToList();

        return new CartResponseDto
        {
            CartId = cart.OrderId,
            DoctorId = cart.DoctorID,
            UpdatedAt = cart.OrderDate,
            TotalAmount = items.Sum(i => i.SubTotal),
            Items = items
        };
    }

    private static OrderResponseDto MapToDto(Order order) => new()
    {
        OrderId = order.OrderId,
        DoctorID = order.DoctorID,
        OrderDate = order.OrderDate,
        TotalAmount = order.TotalAmount,
        OrderStatus = order.OrderStatus,
        PaymentStatus = order.PaymentStatus,
        OrderItems = order.OrderItems.Select(oi => new OrderItemResponseDto
        {
            OrderItemId = oi.OrderItemId,
            OrderId = oi.OrderId,
            DrugId = oi.DrugId,
            DrugName = oi.DrugName,
            Quantity = oi.Quantity,
            UnitPrice = oi.UnitPrice,
            UnitCost = oi.UnitCost,
            TotalCost = oi.TotalCost
        }).ToList()
    };
}
