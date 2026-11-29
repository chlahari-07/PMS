using System.ComponentModel.DataAnnotations;

namespace InventoryService.DTOs;

public class DrugDto
{
    public int DrugId { get; set; }
    public string DrugName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Category { get; set; }
    public decimal Price { get; set; }
    public decimal? LatestPurchasePrice { get; set; }
    public DateTime ExpiryDate { get; set; }
    public int Quantity { get; set; }
    public int MinimumStockQuantity { get; set; }
    public bool IsAvailable { get; set; }
    public bool IsLowStock => Quantity <= MinimumStockQuantity;
    public bool IsExpired => ExpiryDate <= DateTime.UtcNow;
}

public class CreateDrugDto
{
    [Required(ErrorMessage = "Drug name is required.")]
    [StringLength(150, MinimumLength = 2)]
    public string DrugName { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    [MaxLength(100)]
    public string? Category { get; set; }

    [Required]
    [Range(0.01, 100000.00, ErrorMessage = "Price must be greater than zero.")]
    public decimal Price { get; set; }

    [Required]
    public DateTime ExpiryDate { get; set; }

    [Required]
    [Range(0, 1000000, ErrorMessage = "Quantity cannot be negative.")]
    public int Quantity { get; set; }

    [Range(0, 100000)]
    public int MinimumStockQuantity { get; set; } = 20;

    public bool IsAvailable { get; set; } = true;
}

public class UpdateDrugDto
{
    [Required]
    [StringLength(150, MinimumLength = 2)]
    public string DrugName { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    [MaxLength(100)]
    public string? Category { get; set; }

    [Required]
    [Range(0.01, 100000.00)]
    public decimal Price { get; set; }

    [Required]
    public DateTime ExpiryDate { get; set; }

    [Required]
    [Range(0, 1000000)]
    public int Quantity { get; set; }

    [Range(0, 100000)]
    public int MinimumStockQuantity { get; set; } = 20;

    public bool IsAvailable { get; set; }
}

public class SupplierDto
{
    public int SupplierId { get; set; }
    public string SupplierName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
}

public class CreateSupplierDto
{
    [Required(ErrorMessage = "Supplier name is required.")]
    [StringLength(150, MinimumLength = 2)]
    public string SupplierName { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(150)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [Phone]
    [StringLength(20)]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required]
    [StringLength(300)]
    public string Address { get; set; } = string.Empty;
}

public class UpdateSupplierDto : CreateSupplierDto
{
}

public class InventoryDto
{
    public int InventoryId { get; set; }
    public int SupplierId { get; set; }
    public string SupplierName { get; set; } = string.Empty;
    public int DrugId { get; set; }
    public string DrugName { get; set; } = string.Empty;
    public decimal PurchasePrice { get; set; }
    public int QuantitySupplied { get; set; }
    public DateTime SupplyDate { get; set; }
}

public class CreateInventoryStockDto
{
    [Required(ErrorMessage = "SupplierId is required.")]
    [Range(1, int.MaxValue, ErrorMessage = "SupplierId must be greater than zero.")]
    public int SupplierId { get; set; }

    [Required(ErrorMessage = "DrugId is required.")]
    [Range(1, int.MaxValue, ErrorMessage = "DrugId must be greater than zero.")]
    public int DrugId { get; set; }

    [Required(ErrorMessage = "PurchasePrice is required.")]
    [Range(0.01, 1000000.00, ErrorMessage = "Purchase price must be greater than zero.")]
    public decimal PurchasePrice { get; set; }

    [Required(ErrorMessage = "QuantitySupplied is required.")]
    [Range(1, 1000000, ErrorMessage = "Quantity supplied must be greater than zero.")]
    public int QuantitySupplied { get; set; }

    public DateTime? SupplyDate { get; set; }
}

public class DeductStockItemDto
{
    public int DrugId { get; set; }
    public int Quantity { get; set; }
}

public class DeductStockRequestDto
{
    public List<DeductStockItemDto> Items { get; set; } = new();
}

public class StockCheckResultDto
{
    public bool IsAvailable { get; set; }
    public List<string> OutOfStockItems { get; set; } = new();
}
