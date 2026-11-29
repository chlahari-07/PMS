using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace InventoryService.Models;

[Table("Drugs")]
public class Drug
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int DrugId { get; set; }

    [Required]
    [MaxLength(150)]
    public string DrugName { get; set; } = string.Empty;


    [MaxLength(500)]
    public string? Description { get; set; }

    [Required]
    [Column(TypeName = "decimal(18,2)")]
    public decimal Price { get; set; } // Selling Price

    [Required]
    public DateTime ManufacturingDate { get; set; }

    [Required]
    public DateTime ExpiryDate { get; set; }

    [Required]
    public int Quantity { get; set; }

    [Required]
    public int MinimumStockQuantity { get; set; } = 20; // Default minimum stock alert threshold

    public bool IsAvailable { get; set; } = true;

    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedDate { get; set; }

    // Navigation property for 1:M relationship: Drug to Inventory
    [JsonIgnore]
    public ICollection<Inventory> Inventories { get; set; } = new List<Inventory>();
}

[Table("Suppliers")]
public class Supplier
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int SupplierId { get; set; }

    [Required]
    [MaxLength(150)]
    public string SupplierName { get; set; } = string.Empty;

    [Required]
    [MaxLength(150)]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    [MaxLength(20)]
    [Phone]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required]
    [MaxLength(300)]
    public string Address { get; set; } = string.Empty;

    // Navigation property for 1:M relationship: Supplier to Inventory
    [JsonIgnore]
    public ICollection<Inventory> Inventories { get; set; } = new List<Inventory>();
}


[Table("Inventories")]
public class Inventory
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int InventoryId { get; set; }

    [Required]
    [ForeignKey("Supplier")]
    public int SupplierId { get; set; }

    [Required]
    [ForeignKey("Drug")]
    public int DrugId { get; set; }

    [Required]
    [Column(TypeName = "decimal(18,2)")]
    public decimal PurchasePrice { get; set; }

    [Required]
    public int QuantitySupplied { get; set; }

    [Required]
    public DateTime SupplyDate { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public Supplier? Supplier { get; set; }
    public Drug? Drug { get; set; }
}

[Table("StockBatches")]
public class StockBatch
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int StockBatchId { get; set; }

    [Required]
    [ForeignKey("Drug")]
    public int DrugId { get; set; }

    [ForeignKey("Inventory")]
    public int? InventoryId { get; set; } // Null for opening stock without purchase history

    [Column(TypeName = "decimal(18,2)")]
    public decimal? PurchasePrice { get; set; } // Null when opening-stock cost is unknown

    [Required]
    public int InitialQuantity { get; set; }

    [Required]
    public int RemainingQuantity { get; set; }

    [Required]
    public DateTime SupplyDate { get; set; } = DateTime.UtcNow;

    public bool IsOpeningStock { get; set; }

    [JsonIgnore]
    public Drug? Drug { get; set; }

    [JsonIgnore]
    public Inventory? Inventory { get; set; }
}

[Table("OrderBatchAllocations")]
public class OrderBatchAllocation
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int OrderBatchAllocationId { get; set; }

    [Required]
    public int OrderId { get; set; } // Logical FK from OrderService

    [Required]
    public int DrugId { get; set; }

    [Required]
    [ForeignKey("StockBatch")]
    public int StockBatchId { get; set; }

    public int? InventoryId { get; set; }

    [Required]
    public int AllocatedQuantity { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal? PurchasePrice { get; set; }

    public bool IsRestored { get; set; }

    [Required]
    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

    public DateTime? RestoredDate { get; set; }

    [JsonIgnore]
    public StockBatch? StockBatch { get; set; }
}
