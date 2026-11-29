using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace Common;

/// <summary>
/// Validates that a phone number (after trimming surrounding whitespace) is 10 to 14 characters
/// long and contains only digits with an optional leading '+'.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false)]
public sealed class ValidPhoneNumberAttribute : ValidationAttribute
{
    private static readonly Regex PhoneRegex = new(@"^\+?\d+$", RegexOptions.Compiled);

    public static bool IsValidPhoneNumber(string? value, out string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errorMessage = "Phone number is required.";
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length < 10 || trimmed.Length > 14)
        {
            errorMessage = "Phone number must be between 10 and 14 characters after trimming whitespace.";
            return false;
        }

        if (!PhoneRegex.IsMatch(trimmed))
        {
            errorMessage = "Phone number may only contain an optional leading '+' followed by digits.";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is null)
        {
            return ValidationResult.Success; // [Required] handles null
        }

        if (value is not string str || string.IsNullOrWhiteSpace(str))
        {
            return ValidationResult.Success; // [Required] handles empty/whitespace
        }

        return IsValidPhoneNumber(str, out var errorMessage)
            ? ValidationResult.Success
            : new ValidationResult(ErrorMessage ?? errorMessage);
    }
}

public static class UserRoles
{
    public const string Admin = "Admin";
    public const string Doctor = "Doctor";
}

public static class OrderStatuses
{
    public const string Cart = "Cart";
    public const string Pending = "Pending";
    public const string Verified = "Verified";
    public const string PickedUp = "PickedUp";
    public const string Cancelled = "Cancelled";

    public static readonly HashSet<string> ValidStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        Pending,
        Verified,
        PickedUp,
        Cancelled
    };
}

public static class PaymentStatuses
{
    public const string Pending = "Pending";
    public const string Successful = "Successful";
    public const string Failed = "Failed";
    public const string Cancelled = "Cancelled";

    public static readonly HashSet<string> ValidStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        Pending,
        Successful,
        Failed,
        Cancelled
    };
}

public static class ReportTypes
{
    public const string Daily = "Daily";
    public const string Weekly = "Weekly";
    public const string Monthly = "Monthly";
    public const string Yearly = "Yearly";

    public static readonly HashSet<string> ValidReportTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        Daily,
        Weekly,
        Monthly,
        Yearly
    };
}
