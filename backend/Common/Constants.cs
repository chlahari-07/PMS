using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace Common;

/// <summary>
/// Validates that a phone number (after trimming surrounding whitespace) is a valid
/// 10-digit Indian mobile number starting with 6, 7, 8, or 9.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false)]
public sealed class ValidPhoneNumberAttribute : ValidationAttribute
{
    private static readonly Regex IndianMobileRegex = new(@"^[6-9]\d{9}$", RegexOptions.Compiled);

    public static bool IsValidPhoneNumber(string? value, out string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errorMessage = "Phone number is required.";
            return false;
        }

        var trimmed = value.Trim();
        if (!IndianMobileRegex.IsMatch(trimmed))
        {
            errorMessage = "Phone number must be a valid 10-digit Indian mobile number starting with 6, 7, 8, or 9 (no country code, spaces, or special characters).";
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

/// <summary>
/// Validates that a person's name is 3-100 characters, contains only Unicode alphabetic letters
/// and single spaces between words, with no numbers, special characters, emojis, or consecutive spaces.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false)]
public sealed class ValidPersonNameAttribute : ValidationAttribute
{
    public static bool IsValidPersonName(string? value, out string normalizedName, out string errorMessage)
    {
        normalizedName = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            errorMessage = "Name is required.";
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length < 3 || trimmed.Length > 100)
        {
            errorMessage = "Name must be between 3 and 100 characters.";
            return false;
        }

        if (trimmed.Contains("  ", StringComparison.Ordinal))
        {
            errorMessage = "Name must not contain multiple consecutive spaces.";
            return false;
        }

        foreach (char c in trimmed)
        {
            if (c != ' ' && !char.IsLetter(c))
            {
                errorMessage = "Name must contain only alphabetic letters and spaces (no numbers, special characters, or emojis).";
                return false;
            }
        }

        normalizedName = trimmed;
        errorMessage = string.Empty;
        return true;
    }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is null)
        {
            return ValidationResult.Success;
        }

        if (value is not string str || string.IsNullOrWhiteSpace(str))
        {
            return ValidationResult.Success;
        }

        return IsValidPersonName(str, out _, out var errorMessage)
            ? ValidationResult.Success
            : new ValidationResult(ErrorMessage ?? errorMessage);
    }
}

/// <summary>
/// Strict email format validator (rejects malformed local parts, consecutive dots, spaces, and invalid domains).
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false)]
public class ValidEmailFormatAttribute : ValidationAttribute
{
    private static readonly Regex LocalPartRegex = new(@"^[A-Za-z0-9._%+-]+$", RegexOptions.Compiled);
    private static readonly Regex DomainLabelRegex = new(@"^[A-Za-z0-9-]+$", RegexOptions.Compiled);
    private static readonly Regex TldRegex = new(@"^[A-Za-z]{2,}$", RegexOptions.Compiled);

    public static bool IsValidStrictEmail(string? value, out string normalizedEmail, out string errorMessage)
    {
        normalizedEmail = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            errorMessage = "Email is required.";
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > 150)
        {
            errorMessage = "Email must not exceed 150 characters.";
            return false;
        }

        if (trimmed.Any(char.IsWhiteSpace))
        {
            errorMessage = "Email must not contain spaces.";
            return false;
        }

        var parts = trimmed.Split('@');
        if (parts.Length != 2)
        {
            errorMessage = "Invalid email format.";
            return false;
        }

        var local = parts[0];
        var domain = parts[1];

        if (string.IsNullOrEmpty(local) || local.Length > 64 ||
            local.StartsWith('.') || local.EndsWith('.') ||
            local.Contains("..", StringComparison.Ordinal) ||
            !LocalPartRegex.IsMatch(local))
        {
            errorMessage = "Invalid email format.";
            return false;
        }

        if (string.IsNullOrEmpty(domain) ||
            domain.StartsWith('.') || domain.EndsWith('.') ||
            domain.Contains("..", StringComparison.Ordinal))
        {
            errorMessage = "Invalid email domain format.";
            return false;
        }

        var domainLabels = domain.Split('.');
        if (domainLabels.Length < 2)
        {
            errorMessage = "Invalid email domain format.";
            return false;
        }

        foreach (var label in domainLabels)
        {
            if (string.IsNullOrEmpty(label) || label.Length > 63 ||
                label.StartsWith('-') || label.EndsWith('-') ||
                !DomainLabelRegex.IsMatch(label))
            {
                errorMessage = "Invalid email domain format.";
                return false;
            }
        }

        if (!TldRegex.IsMatch(domainLabels[^1]))
        {
            errorMessage = "Invalid email domain format.";
            return false;
        }

        normalizedEmail = trimmed.ToLowerInvariant();
        errorMessage = string.Empty;
        return true;
    }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is null)
        {
            return ValidationResult.Success;
        }

        if (value is not string str || string.IsNullOrWhiteSpace(str))
        {
            return ValidationResult.Success;
        }

        return IsValidStrictEmail(str, out _, out var errorMessage)
            ? ValidationResult.Success
            : new ValidationResult(ErrorMessage ?? errorMessage);
    }
}

/// <summary>
/// Validates strict email format AND restricts registration emails to the 5 approved domains.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false)]
public sealed class ValidAllowedEmailAttribute : ValidEmailFormatAttribute
{
    public static readonly HashSet<string> AllowedDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "pharmacy.com",
        "gmail.com",
        "yahoo.com",
        "capgemini.com",
        "outlook.com"
    };

    public static bool IsValidAllowedEmail(string? value, out string normalizedEmail, out string errorMessage)
    {
        if (!IsValidStrictEmail(value, out normalizedEmail, out errorMessage))
        {
            return false;
        }

        var domain = normalizedEmail.Split('@')[1];
        if (!AllowedDomains.Contains(domain))
        {
            normalizedEmail = string.Empty;
            errorMessage = "Email domain is not supported. Allowed domains: pharmacy.com, gmail.com, yahoo.com, capgemini.com, outlook.com.";
            return false;
        }

        return true;
    }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is null)
        {
            return ValidationResult.Success;
        }

        if (value is not string str || string.IsNullOrWhiteSpace(str))
        {
            return ValidationResult.Success;
        }

        return IsValidAllowedEmail(str, out _, out var errorMessage)
            ? ValidationResult.Success
            : new ValidationResult(ErrorMessage ?? errorMessage);
    }
}

/// <summary>
/// Validates password complexity: 8-64 chars, uppercase, lowercase, digit, special character, no whitespace.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false)]
public sealed class ValidPasswordAttribute : ValidationAttribute
{
    public static bool IsValidPassword(string? value, out string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errorMessage = "Password is required.";
            return false;
        }

        if (value.Any(char.IsWhiteSpace))
        {
            errorMessage = "Password must not contain spaces or whitespace.";
            return false;
        }

        if (value.Length < 8)
        {
            errorMessage = "Password must be at least 8 characters long.";
            return false;
        }

        if (value.Length > 64)
        {
            errorMessage = "Password must not exceed 64 characters.";
            return false;
        }

        if (!value.Any(char.IsUpper))
        {
            errorMessage = "Password must contain at least one uppercase letter.";
            return false;
        }

        if (!value.Any(char.IsLower))
        {
            errorMessage = "Password must contain at least one lowercase letter.";
            return false;
        }

        if (!value.Any(char.IsDigit))
        {
            errorMessage = "Password must contain at least one numeric digit.";
            return false;
        }

        if (!value.Any(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c)))
        {
            errorMessage = "Password must contain at least one special character.";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is null)
        {
            return ValidationResult.Success;
        }

        if (value is not string str || string.IsNullOrWhiteSpace(str))
        {
            return ValidationResult.Success;
        }

        return IsValidPassword(str, out var errorMessage)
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
