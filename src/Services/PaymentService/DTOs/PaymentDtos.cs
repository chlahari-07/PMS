using System.ComponentModel.DataAnnotations;

namespace PaymentService.DTOs;

public class SimulatePaymentRequest
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "OrderId must be greater than zero.")]
    public int OrderId { get; set; }

    [Required]
    [RegularExpression("^(?i:UPI|Card|Net Banking|Netbanking|Cash)$", ErrorMessage = "PaymentMethod must be one of: UPI, Card, Net Banking, Cash.")]
    public string PaymentMethod { get; set; } = "UPI";

    [Required]
    [RegularExpression("^(?i:Success|Failure)$", ErrorMessage = "Outcome must be either 'Success' or 'Failure'.")]
    public string Outcome { get; set; } = "Success";
}

public class PaymentResponseDto
{
    public int PaymentId { get; set; }
    public int OrderId { get; set; }
    public decimal Amount { get; set; }
    public DateTime PaymentDate { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
}

public class PaymentStatusDto
{
    public int OrderId { get; set; }
    public string PaymentStatus { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateTime PaymentDate { get; set; }
}

public class OrderValidationResultDto
{
    public int OrderId { get; set; }
    public int DoctorID { get; set; }
    public decimal TotalAmount { get; set; }
    public string OrderStatus { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
}

public class OrderPaymentSyncResultDto
{
    public int OrderId { get; set; }
    public string OrderStatus { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public bool WasCancelled { get; set; }
    public string Message { get; set; } = string.Empty;
}
