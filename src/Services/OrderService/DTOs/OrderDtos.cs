using System.ComponentModel.DataAnnotations;

namespace OrderService.DTOs;

public class AddToCartDto
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "DrugId must be greater than zero.")]
    public int DrugId { get; set; }

    [Required]
    [Range(1, 1000, ErrorMessage = "Quantity must be between 1 and 1000.")]
    public int Quantity { get; set; }
}

public class UpdateCartItemDto
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Quantity must be greater than zero.")]
    public int Quantity { get; set; }
}

public class CartItemResponseDto
{
    public int CartItemId { get; set; }
    public int CartId { get; set; }
    public int DrugId { get; set; }
    public string DrugName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal SubTotal => Quantity * UnitPrice;
}

public class CartResponseDto
{
    public int CartId { get; set; }
    public int DoctorId { get; set; }
    public DateTime UpdatedAt { get; set; }
    public decimal TotalAmount { get; set; }
    public List<CartItemResponseDto> Items { get; set; } = new();
}

public class OrderItemResponseDto
{
    public int OrderItemId { get; set; }
    public int OrderId { get; set; }
    public int DrugId { get; set; }
    public string DrugName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal? UnitCost { get; set; }
    public decimal? TotalCost { get; set; }
    public decimal SubTotal => Quantity * UnitPrice;
}

public class OrderResponseDto
{
    public int OrderId { get; set; }
    public int DoctorID { get; set; }
    public DateTime OrderDate { get; set; }
    public decimal TotalAmount { get; set; }
    public string OrderStatus { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public List<OrderItemResponseDto> OrderItems { get; set; } = new();
}

public class InternalPaymentStatusUpdateDto
{
    [Required]
    public string PaymentStatus { get; set; } = string.Empty;

    public string? TransactionReference { get; set; }

    public string? Reason { get; set; }
}

public class OrderPaymentSyncResultDto
{
    public int OrderId { get; set; }
    public string OrderStatus { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public bool WasCancelled { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class ValidateOrderResultDto
{
    public int OrderId { get; set; }
    public bool IsValid { get; set; }
    public string CurrentStatus { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public int ItemCount { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class InterServiceDeductStockItem
{
    public int DrugId { get; set; }
    public int Quantity { get; set; }
}

public class InterServiceDeductStockRequest
{
    public int? OrderId { get; set; }
    public List<InterServiceDeductStockItem> Items { get; set; } = new();
}

public class InterServiceDeductedDrugCost
{
    public int DrugId { get; set; }
    public int Quantity { get; set; }
    public decimal? TotalCost { get; set; }
    public decimal? UnitCost { get; set; }
    public bool HasUnknownCost { get; set; }
}

public class InterServiceDeductStockData
{
    public int? OrderId { get; set; }
    public List<InterServiceDeductedDrugCost> DrugCosts { get; set; } = new();
}

public class InterServiceDeductStockResult
{
    public bool Success { get; set; }
    public List<InterServiceDeductedDrugCost> DrugCosts { get; set; } = new();
}

public class DrugValidationDto
{
    public int DrugId { get; set; }
    public string DrugName { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal? LatestPurchasePrice { get; set; }
    public int Quantity { get; set; }
    public bool IsAvailable { get; set; }
    public DateTime ExpiryDate { get; set; }
}
