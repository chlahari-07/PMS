using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PaymentService.DTOs;
using PaymentService.Models;
using PaymentService.Repositories;
using PharmacyManagement.Common.Models;

namespace PaymentService.Services;

public interface IPaymentService
{
    Task<ApiResponse<PaymentResponseDto>> ProcessPaymentAsync(ProcessPaymentDto dto, int? authenticatedDoctorId = null);
    Task<ApiResponse<PaymentResponseDto>> SimulatePaymentAsync(SimulatePaymentDto dto, int? authenticatedDoctorId = null);
    Task<ApiResponse<PaymentResponseDto>> GetPaymentByOrderIdAsync(int orderId);
    Task<ApiResponse<PaymentResponseDto>> GetPaymentByIdAsync(int paymentId);
    Task<ApiResponse<IEnumerable<PaymentResponseDto>>> GetAllPaymentsAsync();
    Task<ApiResponse<PaymentResponseDto>> UpdatePaymentStatusAsync(int paymentId, string newStatus);
}

/// <summary>
/// Handles payment simulation and transaction recording.
/// IMPORTANT: Payment processing is strictly simulated. No actual financial transactions or external payment gateways are used.
/// </summary>
public class PaymentServiceClass : IPaymentService
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IOrderServiceClient _orderServiceClient;
    private readonly ILogger<PaymentServiceClass> _logger;

    public PaymentServiceClass(
        IPaymentRepository paymentRepository,
        IOrderServiceClient orderServiceClient,
        ILogger<PaymentServiceClass> logger)
    {
        _paymentRepository = paymentRepository;
        _orderServiceClient = orderServiceClient;
        _logger = logger;
    }

    private async Task<(bool Allowed, string? ErrorMessage)> ValidateOrderAsync(
        int orderId,
        decimal amount,
        int? authenticatedDoctorId)
    {
        if (orderId <= 0)
        {
            return (false, "OrderId must be greater than zero.");
        }

        if (amount <= 0)
        {
            return (false, "Payment amount must be greater than zero.");
        }

        // Inter-service call to verify order existence, ownership, status, and total with OrderService
        var lookup = await _orderServiceClient.GetOrderForValidationAsync(orderId);
        if (lookup.ServiceUnavailable)
        {
            return (false, lookup.ErrorMessage ?? "OrderService is currently unavailable.");
        }

        if (!lookup.Found || lookup.Order == null)
        {
            return (false, $"Order {orderId} does not exist.");
        }

        var order = lookup.Order;

        if (authenticatedDoctorId.HasValue && order.DoctorID != authenticatedDoctorId.Value)
        {
            return (false, "Access denied: You can only pay for your own orders.");
        }

        if (!string.Equals(order.Status, OrderStatuses.Pending, StringComparison.OrdinalIgnoreCase))
        {
            return (false, $"Cannot process payment for order {orderId} with status '{order.Status}'. Only Pending orders can be paid.");
        }

        // Amount verification: payment amount must match order total
        if (order.TotalAmount <= 0 || Math.Abs(order.TotalAmount - amount) > 0.01m)
        {
            return (false, $"Payment amount (${amount:F2}) does not match the actual order total (${order.TotalAmount:F2}).");
        }

        return (true, null);
    }

    public async Task<ApiResponse<PaymentResponseDto>> ProcessPaymentAsync(ProcessPaymentDto dto, int? authenticatedDoctorId = null)
    {
        if (dto == null)
        {
            return ApiResponse<PaymentResponseDto>.FailureResult("Payment request is required.");
        }

        return await ExecutePaymentWorkflowAsync(
            dto.OrderId,
            dto.Amount,
            string.IsNullOrWhiteSpace(dto.PaymentMethod) ? "CreditCard" : dto.PaymentMethod.Trim(),
            simulateFailure: false,
            authenticatedDoctorId,
            "Payment processed successfully (Simulated).");
    }

    public async Task<ApiResponse<PaymentResponseDto>> SimulatePaymentAsync(SimulatePaymentDto dto, int? authenticatedDoctorId = null)
    {
        if (dto == null)
        {
            return ApiResponse<PaymentResponseDto>.FailureResult("Payment simulation request is required.");
        }

        return await ExecutePaymentWorkflowAsync(
            dto.OrderId,
            dto.Amount,
            string.IsNullOrWhiteSpace(dto.PaymentMethod) ? "UPI" : dto.PaymentMethod.Trim(),
            dto.SimulateFailure,
            authenticatedDoctorId,
            "Payment simulation successful: COMPLETED (Simulated). No real money was transferred.");
    }

    private async Task<ApiResponse<PaymentResponseDto>> ExecutePaymentWorkflowAsync(
        int orderId,
        decimal amount,
        string paymentMethod,
        bool simulateFailure,
        int? authenticatedDoctorId,
        string successMessage)
    {
        var (allowed, error) = await ValidateOrderAsync(orderId, amount, authenticatedDoctorId);
        if (!allowed)
        {
            return ApiResponse<PaymentResponseDto>.FailureResult(error ?? "Payment validation failed.");
        }

        // 1:1 check: ensure payment doesn't already exist as Completed for this order
        var existing = await _paymentRepository.GetByOrderIdAsync(orderId);
        if (existing != null && string.Equals(existing.PaymentStatus, PaymentStatuses.Completed, StringComparison.OrdinalIgnoreCase))
        {
            return ApiResponse<PaymentResponseDto>.FailureResult(
                $"Payment for Order {orderId} has already been completed.",
                new List<string> { "Order is already paid." });
        }

        string txnRef = (simulateFailure ? "SIM-FAILED-" : "SIM-TXN-") + Guid.NewGuid().ToString("N")[..12].ToUpper();

        // Explicit failure simulation path
        if (simulateFailure)
        {
            var failedPayment = await UpsertPaymentAsync(existing, orderId, amount, paymentMethod, PaymentStatuses.Failed, txnRef);
            return ApiResponse<PaymentResponseDto>.FailureResult(
                "Payment simulation resulted in: FAILED (Simulated).",
                new List<string> { $"Transaction reference: {failedPayment.TransactionReference}" });
        }

        // Two-phase saga across PaymentDB and OrderDB:
        // Phase 1: Record Pending payment (enforces 1:1 OrderId uniqueness before cross-service call)
        Payment payment;
        try
        {
            payment = await UpsertPaymentAsync(existing, orderId, amount, paymentMethod, PaymentStatuses.Pending, txnRef);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Concurrent duplicate payment attempt detected for OrderId {OrderId}.", orderId);
            return ApiResponse<PaymentResponseDto>.FailureResult(
                $"A payment record already exists for Order {orderId}.",
                new List<string> { "Duplicate payment rejected." });
        }

        // Phase 2: Verify the order in OrderService via internal service key
        bool verified = await _orderServiceClient.UpdateOrderStatusToVerifiedAsync(orderId);
        if (!verified)
        {
            // Compensation: mark payment Failed so PaymentDB and OrderDB stay consistent
            _logger.LogError(
                "Order verification failed in OrderService for OrderId {OrderId} (PaymentId {PaymentId}). Compensating payment status to Failed.",
                orderId, payment.PaymentId);

            payment.PaymentStatus = PaymentStatuses.Failed;
            await _paymentRepository.UpdateAsync(payment);

            return ApiResponse<PaymentResponseDto>.FailureResult(
                $"Payment could not be completed because OrderService failed to verify Order {orderId}. Payment was marked as Failed.",
                new List<string> { "Order verification failed in OrderService." });
        }

        // Phase 3: Finalize payment as Completed after OrderService confirmed verification
        payment.PaymentStatus = PaymentStatuses.Completed;
        await _paymentRepository.UpdateAsync(payment);

        return ApiResponse<PaymentResponseDto>.SuccessResult(MapToDto(payment), successMessage);
    }

    private async Task<Payment> UpsertPaymentAsync(
        Payment? existing,
        int orderId,
        decimal amount,
        string paymentMethod,
        string status,
        string txnRef)
    {
        if (existing != null)
        {
            existing.Amount = amount;
            existing.PaymentMethod = paymentMethod;
            existing.PaymentStatus = status;
            existing.PaymentDate = DateTime.UtcNow;
            existing.TransactionReference = txnRef;
            await _paymentRepository.UpdateAsync(existing);
            return existing;
        }

        var payment = new Payment
        {
            OrderId = orderId,
            Amount = amount,
            PaymentDate = DateTime.UtcNow,
            PaymentMethod = paymentMethod,
            PaymentStatus = status,
            TransactionReference = txnRef
        };

        return await _paymentRepository.AddAsync(payment);
    }

    public async Task<ApiResponse<PaymentResponseDto>> GetPaymentByOrderIdAsync(int orderId)
    {
        var payment = await _paymentRepository.GetByOrderIdAsync(orderId);
        if (payment == null)
        {
            return ApiResponse<PaymentResponseDto>.FailureResult($"No payment record found for Order ID {orderId}.");
        }
        return ApiResponse<PaymentResponseDto>.SuccessResult(MapToDto(payment));
    }

    public async Task<ApiResponse<PaymentResponseDto>> GetPaymentByIdAsync(int paymentId)
    {
        var payment = await _paymentRepository.GetByIdAsync(paymentId);
        if (payment == null)
        {
            return ApiResponse<PaymentResponseDto>.FailureResult($"Payment ID {paymentId} not found.");
        }
        return ApiResponse<PaymentResponseDto>.SuccessResult(MapToDto(payment));
    }

    public async Task<ApiResponse<IEnumerable<PaymentResponseDto>>> GetAllPaymentsAsync()
    {
        var payments = await _paymentRepository.GetAllAsync();
        var dtos = payments.Select(MapToDto);
        return ApiResponse<IEnumerable<PaymentResponseDto>>.SuccessResult(dtos, "Payments retrieved successfully.");
    }

    public async Task<ApiResponse<PaymentResponseDto>> UpdatePaymentStatusAsync(int paymentId, string newStatus)
    {
        var payment = await _paymentRepository.GetByIdAsync(paymentId);
        if (payment == null)
        {
            return ApiResponse<PaymentResponseDto>.FailureResult($"Payment ID {paymentId} not found.");
        }

        payment.PaymentStatus = newStatus;
        await _paymentRepository.UpdateAsync(payment);

        return ApiResponse<PaymentResponseDto>.SuccessResult(MapToDto(payment), $"Payment status updated to {newStatus}.");
    }

    private static PaymentResponseDto MapToDto(Payment payment) => new()
    {
        PaymentId = payment.PaymentId,
        OrderId = payment.OrderId,
        Amount = payment.Amount,
        PaymentDate = payment.PaymentDate,
        PaymentMethod = payment.PaymentMethod,
        PaymentStatus = payment.PaymentStatus,
        TransactionReference = payment.TransactionReference
    };
}
