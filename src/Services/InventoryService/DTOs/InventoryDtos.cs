using System.ComponentModel.DataAnnotations;
using Common;

namespace InventoryService.DTOs;

public class DrugDto
{
    public int DrugId { get; set; }
    public string DrugName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public decimal? LatestPurchasePrice { get; set; }
    public DateTime ManufacturingDate { get; set; }
    public DateTime ExpiryDate { get; set; }
    public int Quantity { get; set; }
    public int MinimumStockQuantity { get; set; }
    public bool IsAvailable { get; set; }
    public bool IsLowStock => Quantity <= MinimumStockQuantity;
    public bool IsExpired => ExpiryDate <= DateTime.UtcNow;
}

public static class DrugValidationHelper
{
    private static readonly HashSet<char> AllowedDrugPunctuation = new() { ' ', '-', '.', '(', ')', '/', '%', '+', ',' };

    public static void ValidateDrugName(string? drugName, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(drugName))
        {
            errors.Add("Drug name is required.");
            return;
        }

        var trimmed = drugName.Trim();
        if (trimmed.Length < 2 || trimmed.Length > 150)
        {
            errors.Add("Drug name must be between 2 and 150 characters.");
            return;
        }

        if (trimmed.Contains("  ", StringComparison.Ordinal))
        {
            errors.Add("Drug name must not contain multiple consecutive spaces.");
        }

        bool hasLetter = false;
        foreach (char c in trimmed)
        {
            if (char.IsLetter(c))
            {
                hasLetter = true;
            }
            else if (!char.IsDigit(c) && !AllowedDrugPunctuation.Contains(c))
            {
                errors.Add("Drug name contains invalid special characters.");
                break;
            }
        }

        if (!hasLetter)
        {
            errors.Add("Drug name must contain meaningful alphabetic characters.");
        }
    }

    public static List<string> Validate(
        decimal price,
        int quantity,
        int minimumStockQuantity,
        DateTime manufacturingDate,
        DateTime expiryDate)
    {
        var errors = new List<string>();
        var today = DateTime.UtcNow.Date;

        if (price <= 0)
        {
            errors.Add("Medicine price must be greater than zero.");
        }

        if (minimumStockQuantity < 5)
        {
            errors.Add("Minimum stock quantity must be at least 5.");
        }

        if (quantity <= 0)
        {
            errors.Add("Quantity must be greater than zero.");
        }
        else if (quantity <= minimumStockQuantity)
        {
            errors.Add("Quantity must be strictly greater than MinimumStockQuantity.");
        }

        if (manufacturingDate == default || manufacturingDate.Year < 1900)
        {
            errors.Add("Manufacturing date is invalid.");
        }
        else if (manufacturingDate.Date > today)
        {
            errors.Add("Manufacturing date cannot be in the future.");
        }

        if (expiryDate == default || expiryDate.Year < 1900)
        {
            errors.Add("Expiry date is invalid.");
        }
        else
        {
            if (expiryDate.Date < today.AddDays(30))
            {
                errors.Add("Expiry date must be at least 30 days after the current date.");
            }

            if (manufacturingDate != default && manufacturingDate.Year >= 1900 && manufacturingDate.Date >= expiryDate.Date)
            {
                errors.Add("Manufacturing date must be earlier than ExpiryDate.");
            }
        }

        return errors;
    }
}

public class CreateDrugDto : IValidatableObject
{
    [Required(ErrorMessage = "Drug name is required.")]
    [StringLength(150, MinimumLength = 2)]
    public string DrugName { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    [Required]
    [Range(0.01, 100000.00, ErrorMessage = "Price must be greater than zero.")]
    public decimal Price { get; set; }

    [Required(ErrorMessage = "Manufacturing date is required.")]
    public DateTime ManufacturingDate { get; set; }

    [Required]
    public DateTime ExpiryDate { get; set; }

    [Required]
    [Range(1, 1000000, ErrorMessage = "Quantity must be greater than zero.")]
    public int Quantity { get; set; }

    [Range(5, 100000, ErrorMessage = "Minimum stock quantity must be at least 5.")]
    public int MinimumStockQuantity { get; set; } = 20;

    public bool IsAvailable { get; set; } = true;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var errors = new List<string>();
        DrugValidationHelper.ValidateDrugName(DrugName, errors);
        errors.AddRange(DrugValidationHelper.Validate(Price, Quantity, MinimumStockQuantity, ManufacturingDate, ExpiryDate));
        foreach (var error in errors)
        {
            yield return new ValidationResult(error);
        }
    }
}

public class UpdateDrugDto : IValidatableObject
{
    [Required(ErrorMessage = "Drug name is required.")]
    [StringLength(150, MinimumLength = 2)]
    public string DrugName { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    [Required]
    [Range(0.01, 100000.00, ErrorMessage = "Price must be greater than zero.")]
    public decimal Price { get; set; }

    [Required(ErrorMessage = "Manufacturing date is required.")]
    public DateTime ManufacturingDate { get; set; }

    [Required]
    public DateTime ExpiryDate { get; set; }

    [Required]
    [Range(1, 1000000, ErrorMessage = "Quantity must be greater than zero.")]
    public int Quantity { get; set; }

    [Range(5, 100000, ErrorMessage = "Minimum stock quantity must be at least 5.")]
    public int MinimumStockQuantity { get; set; } = 20;

    public bool IsAvailable { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var errors = new List<string>();
        DrugValidationHelper.ValidateDrugName(DrugName, errors);
        errors.AddRange(DrugValidationHelper.Validate(Price, Quantity, MinimumStockQuantity, ManufacturingDate, ExpiryDate));
        foreach (var error in errors)
        {
            yield return new ValidationResult(error);
        }
    }
}

public class SupplierDto
{
    public int SupplierId { get; set; }
    public string SupplierName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
}

public class CreateSupplierDto : IValidatableObject
{
    [Required(ErrorMessage = "Supplier name is required.")]
    [StringLength(150, MinimumLength = 2, ErrorMessage = "Supplier name must be between 2 and 150 characters.")]
    public string SupplierName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email is required.")]
    [ValidEmailFormat]
    [StringLength(150)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Phone number is required.")]
    [ValidPhoneNumber]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Address is required.")]
    [StringLength(300, MinimumLength = 5, ErrorMessage = "Address must be between 5 and 300 characters.")]
    public string Address { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(SupplierName))
        {
            var trimmedName = SupplierName.Trim();
            if (trimmedName.Length < 2 || trimmedName.Length > 150)
            {
                yield return new ValidationResult("Supplier name must be between 2 and 150 characters.");
            }
            else if (trimmedName.Contains("  ", StringComparison.Ordinal))
            {
                yield return new ValidationResult("Supplier name must not contain multiple consecutive spaces.");
            }
            else if (trimmedName.Any(c => c != ' ' && !char.IsLetter(c)))
            {
                yield return new ValidationResult("Supplier name must contain only alphabetic letters and spaces.");
            }
        }

        if (Address != null && string.IsNullOrWhiteSpace(Address))
        {
            yield return new ValidationResult("Address cannot be empty or whitespace.");
        }
    }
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

public class CreateInventoryStockDto : IValidatableObject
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

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (SupplyDate.HasValue)
        {
            if (SupplyDate.Value == default || SupplyDate.Value.Year < 1900)
            {
                yield return new ValidationResult("Supply date is invalid.");
            }
            else if (SupplyDate.Value.Date > DateTime.UtcNow.Date)
            {
                yield return new ValidationResult("Supply date cannot be in the future.");
            }
        }
    }
}

public class DeductStockItemDto
{
    public int DrugId { get; set; }
    public int Quantity { get; set; }
}

public class DeductStockRequestDto
{
    public int? OrderId { get; set; }
    public List<DeductStockItemDto> Items { get; set; } = new();
}

public class DeductedDrugCostDto
{
    public int DrugId { get; set; }
    public int Quantity { get; set; }
    public decimal? TotalCost { get; set; }
    public decimal? UnitCost { get; set; }
    public bool HasUnknownCost { get; set; }
}

public class DeductStockResultDto
{
    public int? OrderId { get; set; }
    public List<DeductedDrugCostDto> DrugCosts { get; set; } = new();
}

public class StockCheckResultDto
{
    public bool IsAvailable { get; set; }
    public List<string> OutOfStockItems { get; set; } = new();
}
