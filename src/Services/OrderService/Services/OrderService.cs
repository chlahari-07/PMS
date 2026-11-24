using Microsoft.Extensions.Logging;
using OrderService.DTOs;
using OrderService.Models;
using OrderService.Repositories;
using PharmacyManagement.Common.Models;

namespace OrderService.Services;

public interface IOrderService
{
    Task<ApiResponse<OrderResponseDto>> CreateOrderAsync(int doctorId, CreateOrderDto dto);
    Task<ApiResponse<OrderResponseDto>> AddToCartAsync(int doctorId, AddToCartDto dto);
    Task<ApiResponse<IEnumerable<OrderResponseDto>>> GetCartAsync(int doctorId);
    Task<ApiResponse<IEnumerable<OrderResponseDto>>> GetMyOrdersAsync(int doctorId);
    Task<ApiResponse<IEnumerable<OrderResponseDto>>> GetAllOrdersAsync();
    Task<ApiResponse<OrderResponseDto>> GetOrderByIdAsync(int orderId);
    Task<ApiResponse<OrderResponseDto>> VerifyOrderAsync(int orderId);
    Task<ApiResponse<OrderResponseDto>> MarkOrderAsPickedUpAsync(int orderId);
    Task<ApiResponse<IEnumerable<OrderResponseDto>>> GetPickedUpOrdersAsync();
    Task<ApiResponse<OrderResponseDto>> CancelOrderAsync(int orderId);
    Task<ApiResponse<OrderResponseDto>> UpdateOrderStatusAsync(int orderId, string status);
    Task<ApiResponse<ValidateOrderResultDto>> ValidateOrderAsync(int orderId);
}

public class OrderServiceClass : IOrderService
{
    private readonly IOrderRepository _orderRepository;
    private readonly IInventoryServiceClient _inventoryClient;
    private readonly ILogger<OrderServiceClass> _logger;

    public OrderServiceClass(
        IOrderRepository orderRepository,
        IInventoryServiceClient inventoryClient,
        ILogger<OrderServiceClass> logger)
    {
        _orderRepository = orderRepository;
        _inventoryClient = inventoryClient;
        _logger = logger;
    }

    public async Task<ApiResponse<OrderResponseDto>> CreateOrderAsync(int doctorId, CreateOrderDto dto)
    {
        if (doctorId <= 0)
        {
            return ApiResponse<OrderResponseDto>.FailureResult("A valid Doctor ID is required.");
        }

        if (dto?.Items == null || !dto.Items.Any())
        {
            return ApiResponse<OrderResponseDto>.FailureResult("Order must contain at least one item.");
        }

        // Validate DrugIds and quantities are strictly positive
        if (dto.Items.Any(i => i.DrugId <= 0 || i.Quantity <= 0))
        {
            return ApiResponse<OrderResponseDto>.FailureResult("Order item DrugId and quantity must be strictly greater than zero.");
        }

        string targetStatus = string.IsNullOrWhiteSpace(dto.Status) ? OrderStatuses.Pending : dto.Status.Trim();
        if (!string.Equals(targetStatus, OrderStatuses.Pending, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(targetStatus, OrderStatuses.Cart, StringComparison.OrdinalIgnoreCase))
        {
            return ApiResponse<OrderResponseDto>.FailureResult(
                $"Invalid initial order status '{dto.Status}'. New orders must start as 'Pending' or 'Cart'.");
        }

        string normalizedStatus = string.Equals(targetStatus, OrderStatuses.Cart, StringComparison.OrdinalIgnoreCase)
            ? OrderStatuses.Cart
            : OrderStatuses.Pending;

        // Aggregate duplicate DrugIds so stock checks and deductions use total requested quantity per drug
        var aggregatedItems = dto.Items
            .GroupBy(i => i.DrugId)
            .Select(g => new { DrugId = g.Key, Quantity = g.Sum(x => x.Quantity), FirstName = g.First().DrugName })
            .ToList();

        // Server-side price calculation and availability validation from InventoryService
        var validatedItems = new List<OrderItem>();
        foreach (var item in aggregatedItems)
        {
            var drug = await _inventoryClient.GetDrugDetailsAsync(item.DrugId);
            if (drug == null)
            {
                return ApiResponse<OrderResponseDto>.FailureResult(
                    $"Drug with ID {item.DrugId} ('{item.FirstName}') does not exist in Inventory.");
            }

            if (drug.ExpiryDate <= DateTime.UtcNow)
            {
                return ApiResponse<OrderResponseDto>.FailureResult(
                    $"Drug '{drug.DrugName}' has expired ({drug.ExpiryDate:yyyy-MM-dd}) and cannot be ordered.");
            }

            if (!drug.IsAvailable || drug.Quantity < item.Quantity)
            {
                return ApiResponse<OrderResponseDto>.FailureResult(
                    $"Insufficient stock for '{drug.DrugName}'. Requested: {item.Quantity}, Available in inventory: {drug.Quantity}.");
            }

            decimal? purchasePrice = await _inventoryClient.GetLatestPurchasePriceAsync(drug.DrugId);

            // Always use trusted server-side price and medicine name from InventoryService
            validatedItems.Add(new OrderItem
            {
                DrugId = drug.DrugId,
                DrugName = drug.DrugName,
                Quantity = item.Quantity,
                UnitPrice = drug.Price,
                PurchasePrice = purchasePrice
            });
        }

        decimal totalAmount = validatedItems.Sum(i => i.Quantity * i.UnitPrice);

        var order = new Order
        {
            DoctorID = doctorId,
            OrderDate = DateTime.UtcNow,
            TotalAmount = totalAmount,
            Status = normalizedStatus,
            OrderItems = validatedItems
        };

        InterServiceDeductStockRequest? stockDeductRequest = null;

        // If placing an active order (Pending), trigger atomic inventory stock deduction
        if (order.Status == OrderStatuses.Pending)
        {
            stockDeductRequest = new InterServiceDeductStockRequest
            {
                Items = validatedItems.Select(i => new InterServiceDeductStockItem
                {
                    DrugId = i.DrugId,
                    Quantity = i.Quantity
                }).ToList()
            };

            var stockDeducted = await _inventoryClient.DeductStockAsync(stockDeductRequest);
            if (!stockDeducted)
            {
                return ApiResponse<OrderResponseDto>.FailureResult(
                    "Cannot place order. Inventory stock deduction failed or medicine is out of stock.",
                    new List<string> { "Inventory stock deduction failed or medicine is expired/unavailable." });
            }
        }

        try
        {
            var created = await _orderRepository.CreateOrderAsync(order);
            return ApiResponse<OrderResponseDto>.SuccessResult(MapToDto(created), "Order placed successfully.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database error saving order for Doctor {DoctorId}. Initiating stock compensation if applicable.", doctorId);
            if (stockDeductRequest != null)
            {
                var compensated = await _inventoryClient.ReleaseStockAsync(stockDeductRequest);
                if (!compensated)
                {
                    _logger.LogCritical("CRITICAL: Failed to release deducted stock after Order DB failure for Doctor {DoctorId}.", doctorId);
                }
            }
            throw;
        }
    }

    public async Task<ApiResponse<OrderResponseDto>> AddToCartAsync(int doctorId, AddToCartDto dto)
    {
        if (doctorId <= 0)
        {
            return ApiResponse<OrderResponseDto>.FailureResult("A valid Doctor ID is required.");
        }

        if (dto?.Items == null || !dto.Items.Any())
        {
            return ApiResponse<OrderResponseDto>.FailureResult("Cart must contain at least one drug item.");
        }

        if (dto.Items.Any(i => i.DrugId <= 0 || i.Quantity <= 0))
        {
            return ApiResponse<OrderResponseDto>.FailureResult("Item DrugId and quantity must be strictly greater than zero.");
        }

        var aggregatedItems = dto.Items
            .GroupBy(i => i.DrugId)
            .Select(g => new { DrugId = g.Key, Quantity = g.Sum(x => x.Quantity) })
            .ToList();

        // Validate items and retrieve server prices
        var validatedItems = new List<OrderItem>();
        foreach (var item in aggregatedItems)
        {
            var drug = await _inventoryClient.GetDrugDetailsAsync(item.DrugId);
            if (drug == null)
            {
                return ApiResponse<OrderResponseDto>.FailureResult($"Drug with ID {item.DrugId} was not found in Inventory.");
            }

            if (drug.ExpiryDate <= DateTime.UtcNow)
            {
                return ApiResponse<OrderResponseDto>.FailureResult($"Drug '{drug.DrugName}' has expired and cannot be added to cart.");
            }

            if (!drug.IsAvailable || drug.Quantity < item.Quantity)
            {
                return ApiResponse<OrderResponseDto>.FailureResult(
                    $"Insufficient stock for '{drug.DrugName}'. Requested: {item.Quantity}, Available: {drug.Quantity}.");
            }

            decimal? purchasePrice = await _inventoryClient.GetLatestPurchasePriceAsync(drug.DrugId);

            validatedItems.Add(new OrderItem
            {
                DrugId = drug.DrugId,
                DrugName = drug.DrugName,
                Quantity = item.Quantity,
                UnitPrice = drug.Price,
                PurchasePrice = purchasePrice
            });
        }

        // Check if there is an existing tracked Cart order for this doctor
        var existingCart = await _orderRepository.GetActiveCartByDoctorIdAsync(doctorId);

        if (existingCart != null)
        {
            foreach (var item in validatedItems)
            {
                var existingItem = existingCart.OrderItems.FirstOrDefault(oi => oi.DrugId == item.DrugId);
                if (existingItem != null)
                {
                    existingItem.Quantity += item.Quantity;
                    existingItem.UnitPrice = item.UnitPrice;
                    existingItem.PurchasePrice = item.PurchasePrice;
                }
                else
                {
                    existingCart.OrderItems.Add(new OrderItem
                    {
                        OrderId = existingCart.OrderId,
                        DrugId = item.DrugId,
                        DrugName = item.DrugName,
                        Quantity = item.Quantity,
                        UnitPrice = item.UnitPrice,
                        PurchasePrice = item.PurchasePrice
                    });
                }
            }

            existingCart.TotalAmount = existingCart.OrderItems.Sum(i => i.Quantity * i.UnitPrice);
            await _orderRepository.UpdateOrderAsync(existingCart);
            return ApiResponse<OrderResponseDto>.SuccessResult(MapToDto(existingCart), "Drug added to existing cart.");
        }

        // Create new Cart order
        var cartOrder = new Order
        {
            DoctorID = doctorId,
            OrderDate = DateTime.UtcNow,
            TotalAmount = validatedItems.Sum(i => i.Quantity * i.UnitPrice),
            Status = OrderStatuses.Cart,
            OrderItems = validatedItems
        };

        var created = await _orderRepository.CreateOrderAsync(cartOrder);
        return ApiResponse<OrderResponseDto>.SuccessResult(MapToDto(created), "Drug added to new cart.");
    }

    public async Task<ApiResponse<IEnumerable<OrderResponseDto>>> GetCartAsync(int doctorId)
    {
        var orders = await _orderRepository.GetOrdersByDoctorIdAsync(doctorId);
        var cartOrders = orders.Where(o => o.Status == OrderStatuses.Cart).Select(MapToDto);
        return ApiResponse<IEnumerable<OrderResponseDto>>.SuccessResult(cartOrders, "Doctor cart items retrieved.");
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

    public async Task<ApiResponse<OrderResponseDto>> VerifyOrderAsync(int orderId)
    {
        var order = await _orderRepository.GetOrderByIdAsync(orderId);
        if (order == null)
        {
            return ApiResponse<OrderResponseDto>.FailureResult($"Order with ID {orderId} not found.");
        }

        if (!string.Equals(order.Status, OrderStatuses.Pending, StringComparison.OrdinalIgnoreCase))
        {
            return ApiResponse<OrderResponseDto>.FailureResult(
                $"Only Pending orders can be verified. Current status: '{order.Status}'.");
        }

        order.Status = OrderStatuses.Verified;
        await _orderRepository.UpdateOrderAsync(order);

        return ApiResponse<OrderResponseDto>.SuccessResult(MapToDto(order), "Order verified successfully.");
    }

    public async Task<ApiResponse<OrderResponseDto>> MarkOrderAsPickedUpAsync(int orderId)
    {
        var order = await _orderRepository.GetOrderByIdAsync(orderId);
        if (order == null)
        {
            return ApiResponse<OrderResponseDto>.FailureResult($"Order with ID {orderId} not found.");
        }

        if (!string.Equals(order.Status, OrderStatuses.Verified, StringComparison.OrdinalIgnoreCase))
        {
            return ApiResponse<OrderResponseDto>.FailureResult(
                $"Order must be verified before marking as picked up. Current status: '{order.Status}'.");
        }

        order.Status = OrderStatuses.PickedUp;
        await _orderRepository.UpdateOrderAsync(order);

        return ApiResponse<OrderResponseDto>.SuccessResult(MapToDto(order), "Order moved to PickedUp section.");
    }

    public async Task<ApiResponse<IEnumerable<OrderResponseDto>>> GetPickedUpOrdersAsync()
    {
        var orders = await _orderRepository.GetOrdersByStatusAsync(OrderStatuses.PickedUp);
        var dtos = orders.Select(MapToDto);
        return ApiResponse<IEnumerable<OrderResponseDto>>.SuccessResult(dtos, "Picked up orders retrieved successfully.");
    }

    public async Task<ApiResponse<OrderResponseDto>> CancelOrderAsync(int orderId)
    {
        var order = await _orderRepository.GetOrderByIdAsync(orderId);
        if (order == null)
        {
            return ApiResponse<OrderResponseDto>.FailureResult($"Order with ID {orderId} not found.");
        }

        if (string.Equals(order.Status, OrderStatuses.PickedUp, StringComparison.OrdinalIgnoreCase))
        {
            return ApiResponse<OrderResponseDto>.FailureResult("Cannot cancel an order that has already been picked up.");
        }

        if (string.Equals(order.Status, OrderStatuses.Cancelled, StringComparison.OrdinalIgnoreCase))
        {
            return ApiResponse<OrderResponseDto>.FailureResult("Order has already been cancelled.");
        }

        // Release / restore reserved medicine stock back to inventory for active pending or verified orders
        if (string.Equals(order.Status, OrderStatuses.Pending, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(order.Status, OrderStatuses.Verified, StringComparison.OrdinalIgnoreCase))
        {
            if (order.OrderItems.Any())
            {
                var releaseRequest = new InterServiceDeductStockRequest
                {
                    Items = order.OrderItems
                        .GroupBy(oi => oi.DrugId)
                        .Select(g => new InterServiceDeductStockItem
                        {
                            DrugId = g.Key,
                            Quantity = g.Sum(x => x.Quantity)
                        }).ToList()
                };

                var restored = await _inventoryClient.ReleaseStockAsync(releaseRequest);
                if (!restored)
                {
                    _logger.LogWarning("Stock restoration failed for Order {OrderId}; cancellation aborted.", orderId);
                    // If stock restoration fails, do NOT report successful cancellation!
                    return ApiResponse<OrderResponseDto>.FailureResult(
                        "Cannot cancel order. Stock restoration to inventory failed. Please try again.",
                        new List<string> { "InventoryService was unable to restore reserved drug quantities." });
                }
            }
        }

        order.Status = OrderStatuses.Cancelled;
        await _orderRepository.UpdateOrderAsync(order);

        return ApiResponse<OrderResponseDto>.SuccessResult(MapToDto(order), "Order cancelled successfully and reserved stock was released back to inventory.");
    }

    public async Task<ApiResponse<OrderResponseDto>> UpdateOrderStatusAsync(int orderId, string status)
    {
        if (string.IsNullOrWhiteSpace(status) || !OrderStatuses.ValidStatuses.Contains(status.Trim()))
        {
            return ApiResponse<OrderResponseDto>.FailureResult($"Invalid order status '{status}'. Valid: Cart, Pending, Verified, PickedUp, Cancelled.");
        }

        var normalizedTarget = status.Trim();

        if (normalizedTarget.Equals(OrderStatuses.Verified, StringComparison.OrdinalIgnoreCase))
        {
            return await VerifyOrderAsync(orderId);
        }

        if (normalizedTarget.Equals(OrderStatuses.PickedUp, StringComparison.OrdinalIgnoreCase))
        {
            return await MarkOrderAsPickedUpAsync(orderId);
        }

        if (normalizedTarget.Equals(OrderStatuses.Cancelled, StringComparison.OrdinalIgnoreCase))
        {
            return await CancelOrderAsync(orderId);
        }

        var order = await _orderRepository.GetOrderByIdAsync(orderId);
        if (order == null)
        {
            return ApiResponse<OrderResponseDto>.FailureResult($"Order with ID {orderId} not found.");
        }

        return ApiResponse<OrderResponseDto>.FailureResult(
            $"Transition from '{order.Status}' to '{normalizedTarget}' is not permitted. Valid workflow: Pending -> Verified -> PickedUp (or Cancelled before pickup).");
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
        bool notCancelled = order.Status != OrderStatuses.Cancelled;
        bool isValid = hasItems && hasValidAmount && hasValidDoctor && notCancelled;

        var result = new ValidateOrderResultDto
        {
            OrderId = order.OrderId,
            IsValid = isValid,
            CurrentStatus = order.Status,
            TotalAmount = order.TotalAmount,
            ItemCount = order.OrderItems.Count,
            Message = isValid
                ? "Order is valid and ready for admin verification."
                : "Order validation failed: missing items, non-positive amount, or invalid doctor reference."
        };

        return ApiResponse<ValidateOrderResultDto>.SuccessResult(result, result.Message);
    }

    private static OrderResponseDto MapToDto(Order order) => new()
    {
        OrderId = order.OrderId,
        DoctorID = order.DoctorID,
        OrderDate = order.OrderDate,
        TotalAmount = order.TotalAmount,
        Status = order.Status,
        OrderItems = order.OrderItems.Select(oi => new OrderItemResponseDto
        {
            OrderItemId = oi.OrderItemId,
            OrderId = oi.OrderId,
            DrugId = oi.DrugId,
            DrugName = oi.DrugName,
            Quantity = oi.Quantity,
            UnitPrice = oi.UnitPrice,
            PurchasePrice = oi.PurchasePrice
        }).ToList()
    };
}
