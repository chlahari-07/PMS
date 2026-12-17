using System.Collections.Concurrent;
using Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PaymentService.DTOs;
using PaymentService.Models;
using PaymentService.Repositories;

namespace PaymentService.Services;

public interface IPaymentService
{
    Task<(PaymentResponseDto? Data, int StatusCode, string? ErrorMessage)> SimulatePaymentAsync(SimulatePaymentRequest request, int callerUserId, string? callerRole);
    Task<(PaymentResponseDto? Data, int StatusCode, string? ErrorMessage)> GetPaymentByOrderIdAsync(int orderId, int? callerUserId = null, string? callerRole = null);
    Task<(PaymentStatusDto? Data, int StatusCode, string? ErrorMessage)> GetPaymentStatusByOrderIdAsync(int orderId, int? callerUserId = null, string? callerRole = null);
    Task<(IEnumerable<PaymentResponseDto>? Data, int StatusCode, string? ErrorMessage)> GetMyPaymentsAsync(int doctorId);
    Task<IEnumerable<PaymentResponseDto>> GetAllPaymentsAsync();
    Task<(bool Success, int StatusCode, string? ErrorMessage)> CancelPaymentsForOrderInternalAsync(int orderId);
}

public class PaymentServiceClass : IPaymentService
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IOrderServiceClient _orderServiceClient;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<PaymentServiceClass> _logger;
    private static readonly ConcurrentDictionary<int, SemaphoreSlim> _orderPaymentLocks = new();

    public PaymentServiceClass(
        IPaymentRepository paymentRepository,
        IOrderServiceClient orderServiceClient,
        IHostEnvironment environment,
        ILogger<PaymentServiceClass> logger)
    {
        _paymentRepository = paymentRepository;
        _orderServiceClient = orderServiceClient;
        _environment = environment;
        _logger = logger;
    }

    public async Task<(PaymentResponseDto? Data, int StatusCode, string? ErrorMessage)> SimulatePaymentAsync(
        SimulatePaymentRequest request,
        int callerUserId,
        string? callerRole)
    {
        if (request == null)
        {
            return Failure<PaymentResponseDto>(400, "Payment request cannot be null.");
        }

        if (request.OrderId <= 0)
        {
            return Failure<PaymentResponseDto>(400, "OrderId must be greater than zero.");
        }

        if (!_environment.IsDevelopment())
        {
            return Failure<PaymentResponseDto>(403,
                "Payment simulation is restricted to the Development environment.");
        }

        if (!TryParseOutcome(request.Outcome, out bool isSuccess, out string? outcomeError))
        {
            return Failure<PaymentResponseDto>(400, outcomeError!);
        }

        if (!TryParsePaymentMethod(request.PaymentMethod, out string paymentMethod, out string? methodError))
        {
            return Failure<PaymentResponseDto>(400, methodError!);
        }

        var orderLock = _orderPaymentLocks.GetOrAdd(request.OrderId, _ => new SemaphoreSlim(1, 1));
        await orderLock.WaitAsync();
        try
        {
            // 1. Validate order and retrieve authoritative amount & ownership from OrderService
            var lookup = await _orderServiceClient.GetOrderForValidationAsync(request.OrderId);
            if (lookup.IsServiceUnavailable)
            {
                return Failure<PaymentResponseDto>(503, lookup.ErrorMessage ?? "OrderService is currently unavailable.");
            }

            if (lookup.IsNotFound || lookup.Order == null)
            {
                return Failure<PaymentResponseDto>(404, lookup.ErrorMessage ?? $"Order {request.OrderId} was not found.");
            }

            var order = lookup.Order;

            if (string.Equals(callerRole, UserRoles.Doctor, StringComparison.OrdinalIgnoreCase) &&
                order.DoctorID != callerUserId)
            {
                return Failure<PaymentResponseDto>(403, "Access denied: You can only pay for your own orders.");
            }

            if (string.Equals(order.OrderStatus, OrderStatuses.Cancelled, StringComparison.OrdinalIgnoreCase))
            {
                return Failure<PaymentResponseDto>(409,
                    $"Order {request.OrderId} is Cancelled. A cancelled order cannot be paid or reactivated.");
            }

            if (string.Equals(order.OrderStatus, OrderStatuses.Verified, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(order.OrderStatus, OrderStatuses.PickedUp, StringComparison.OrdinalIgnoreCase))
            {
                return Failure<PaymentResponseDto>(409,
                    $"Order {request.OrderId} is already {order.OrderStatus} and paid.");
            }

            if (!string.Equals(order.OrderStatus, OrderStatuses.Pending, StringComparison.OrdinalIgnoreCase))
            {
                return Failure<PaymentResponseDto>(400,
                    $"Order status '{order.OrderStatus}' is not eligible for payment.");
            }

            if (order.TotalAmount <= 0)
            {
                return Failure<PaymentResponseDto>(400, "Order total amount must be greater than zero.");
            }

            // 2. Check existing 1:1 Payment record for this OrderId (supports retry without duplicate rows)
            var existing = await _paymentRepository.GetByOrderIdAsync(request.OrderId);
            if (existing != null && string.Equals(existing.PaymentStatus, PaymentStatuses.Successful, StringComparison.OrdinalIgnoreCase))
            {
                return Failure<PaymentResponseDto>(409,
                    $"Payment for Order {request.OrderId} has already succeeded. Duplicate successful payments are not allowed.");
            }

            if (existing != null && string.Equals(existing.PaymentStatus, PaymentStatuses.Cancelled, StringComparison.OrdinalIgnoreCase))
            {
                return Failure<PaymentResponseDto>(409,
                    $"Payment for Order {request.OrderId} has been cancelled.");
            }

            // 3. Handle Failure outcome (create or update the single Payment record)
            if (!isSuccess)
            {
                var failedPayment = await UpsertPaymentAsync(
                    existing,
                    request.OrderId,
                    order.TotalAmount,
                    paymentMethod,
                    PaymentStatuses.Failed);

                if (failedPayment == null)
                {
                    return Failure<PaymentResponseDto>(409, $"Concurrent payment update conflict for Order {request.OrderId}.");
                }

                var failSync = await _orderServiceClient.SyncPaymentStatusAsync(request.OrderId, PaymentStatuses.Failed);
                if (!failSync.IsSuccess)
                {
                    _logger.LogWarning("OrderService failed-payment sync for Order {OrderId} returned: {Msg}",
                        request.OrderId, failSync.ErrorMessage);
                }

                return (MapToDto(failedPayment), 200, null);
            }

            // 4. Handle Success outcome: persist Pending -> confirm with OrderService -> update to Successful
            var payment = await UpsertPaymentAsync(
                existing,
                request.OrderId,
                order.TotalAmount,
                paymentMethod,
                PaymentStatuses.Pending);

            if (payment == null)
            {
                return Failure<PaymentResponseDto>(409, $"Concurrent payment update conflict for Order {request.OrderId}.");
            }

            var confirmResult = await _orderServiceClient.ConfirmOrderPaymentAsync(request.OrderId);
            if (!confirmResult.IsSuccess)
            {
                if (confirmResult.IsCancelledOrder)
                {
                    // Late successful payment after concurrent cancellation must NOT reactivate the order
                    payment.PaymentStatus = PaymentStatuses.Cancelled;
                    payment.PaymentDate = DateTime.UtcNow;
                    await _paymentRepository.UpdateAsync(payment);

                    return Failure<PaymentResponseDto>(409,
                        $"Order {request.OrderId} was cancelled before payment confirmation. Cancelled order cannot be reactivated.");
                }

                // Compensation: revert Pending payment to Failed if OrderService verification failed
                payment.PaymentStatus = PaymentStatuses.Failed;
                payment.PaymentDate = DateTime.UtcNow;
                await _paymentRepository.UpdateAsync(payment);

                return Failure<PaymentResponseDto>(confirmResult.IsServiceUnavailable ? 503 : 400,
                    $"Payment failed because order verification in OrderService did not succeed: {confirmResult.ErrorMessage}");
            }

            payment.PaymentStatus = PaymentStatuses.Successful;
            payment.PaymentDate = DateTime.UtcNow;
            await _paymentRepository.UpdateAsync(payment);

            return (MapToDto(payment), 200, null);
        }
        finally
        {
            orderLock.Release();
        }
    }

    public async Task<(PaymentResponseDto? Data, int StatusCode, string? ErrorMessage)> GetPaymentByOrderIdAsync(
        int orderId,
        int? callerUserId = null,
        string? callerRole = null)
    {
        if (orderId <= 0)
        {
            return Failure<PaymentResponseDto>(400, "Order ID must be greater than zero.");
        }

        if (string.Equals(callerRole, UserRoles.Doctor, StringComparison.OrdinalIgnoreCase))
        {
            var lookup = await _orderServiceClient.GetOrderForValidationAsync(orderId);
            if (lookup.IsServiceUnavailable)
            {
                return Failure<PaymentResponseDto>(503, lookup.ErrorMessage ?? "OrderService is currently unavailable.");
            }

            if (lookup.IsNotFound || lookup.Order == null)
            {
                return Failure<PaymentResponseDto>(404, lookup.ErrorMessage ?? $"Order {orderId} was not found.");
            }

            if (!callerUserId.HasValue || callerUserId.Value <= 0 || lookup.Order.DoctorID != callerUserId.Value)
            {
                return Failure<PaymentResponseDto>(403, "Access denied: You can only view payments for your own orders.");
            }
        }
        else if (!string.Equals(callerRole, UserRoles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            return Failure<PaymentResponseDto>(403, "Access denied.");
        }

        var payment = await _paymentRepository.GetByOrderIdAsync(orderId);
        if (payment == null)
        {
            return Failure<PaymentResponseDto>(404, $"No payment record found for Order ID {orderId}.");
        }

        return (MapToDto(payment), 200, null);
    }

    public async Task<(PaymentStatusDto? Data, int StatusCode, string? ErrorMessage)> GetPaymentStatusByOrderIdAsync(
        int orderId,
        int? callerUserId = null,
        string? callerRole = null)
    {
        var (payment, statusCode, errorMessage) = await GetPaymentByOrderIdAsync(orderId, callerUserId, callerRole);
        if (payment == null)
        {
            return Failure<PaymentStatusDto>(statusCode, errorMessage ?? "Payment record not found.");
        }

        return (new PaymentStatusDto
        {
            OrderId = payment.OrderId,
            PaymentStatus = payment.PaymentStatus,
            PaymentMethod = payment.PaymentMethod,
            Amount = payment.Amount,
            PaymentDate = payment.PaymentDate
        }, 200, null);
    }

    public async Task<(IEnumerable<PaymentResponseDto>? Data, int StatusCode, string? ErrorMessage)> GetMyPaymentsAsync(int doctorId)
    {
        var ordersResult = await _orderServiceClient.GetOrderIdsForDoctorAsync(doctorId);
        if (!ordersResult.IsSuccess)
        {
            return (null,
                ordersResult.IsServiceUnavailable ? 503 : 400,
                ordersResult.ErrorMessage ?? "Unable to retrieve doctor orders from OrderService.");
        }

        var payments = await _paymentRepository.GetByOrderIdsAsync(ordersResult.OrderIds);
        return (payments.Select(MapToDto), 200, null);
    }

    public async Task<IEnumerable<PaymentResponseDto>> GetAllPaymentsAsync()
    {
        var payments = await _paymentRepository.GetAllAsync();
        return payments.Select(MapToDto);
    }

    public async Task<(bool Success, int StatusCode, string? ErrorMessage)> CancelPaymentsForOrderInternalAsync(int orderId)
    {
        var orderLock = _orderPaymentLocks.GetOrAdd(orderId, _ => new SemaphoreSlim(1, 1));
        await orderLock.WaitAsync();
        try
        {
            var payment = await _paymentRepository.GetByOrderIdAsync(orderId);
            if (payment == null)
            {
                return (true, 200, null);
            }

            if (string.Equals(payment.PaymentStatus, PaymentStatuses.Successful, StringComparison.OrdinalIgnoreCase))
            {
                return (false, 409, $"Payment for Order {orderId} has already succeeded and cannot be cancelled.");
            }

            if (!string.Equals(payment.PaymentStatus, PaymentStatuses.Cancelled, StringComparison.OrdinalIgnoreCase))
            {
                payment.PaymentStatus = PaymentStatuses.Cancelled;
                payment.PaymentDate = DateTime.UtcNow;
                await _paymentRepository.UpdateAsync(payment);
            }

            return (true, 200, null);
        }
        finally
        {
            orderLock.Release();
        }
    }

    private async Task<Payment?> UpsertPaymentAsync(
        Payment? existing,
        int orderId,
        decimal amount,
        string paymentMethod,
        string paymentStatus)
    {
        try
        {
            if (existing != null)
            {
                existing.Amount = amount;
                existing.PaymentMethod = paymentMethod;
                existing.PaymentStatus = paymentStatus;
                existing.PaymentDate = DateTime.UtcNow;
                await _paymentRepository.UpdateAsync(existing);
                return existing;
            }

            var payment = new Payment
            {
                OrderId = orderId,
                Amount = amount,
                PaymentDate = DateTime.UtcNow,
                PaymentMethod = paymentMethod,
                PaymentStatus = paymentStatus
            };

            return await _paymentRepository.AddAsync(payment);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Unique/concurrency conflict while saving payment for OrderId {OrderId}.", orderId);
            return null;
        }
    }

    private static bool TryParsePaymentMethod(string? method, out string paymentMethod, out string? error)
    {
        var trimmed = method?.Trim();
        if (string.Equals(trimmed, "UPI", StringComparison.OrdinalIgnoreCase))
        {
            paymentMethod = "UPI";
            error = null;
            return true;
        }

        if (string.Equals(trimmed, "Card", StringComparison.OrdinalIgnoreCase))
        {
            paymentMethod = "Card";
            error = null;
            return true;
        }

        if (string.Equals(trimmed, "Net Banking", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "Netbanking", StringComparison.OrdinalIgnoreCase))
        {
            paymentMethod = "Net Banking";
            error = null;
            return true;
        }

        if (string.Equals(trimmed, "Cash", StringComparison.OrdinalIgnoreCase))
        {
            paymentMethod = "Cash";
            error = null;
            return true;
        }

        paymentMethod = string.Empty;
        error = "PaymentMethod must be one of: UPI, Card, Net Banking, Cash.";
        return false;
    }

    private static bool TryParseOutcome(string? outcome, out bool isSuccess, out string? error)
    {
        if (string.Equals(outcome?.Trim(), "Success", StringComparison.OrdinalIgnoreCase))
        {
            isSuccess = true;
            error = null;
            return true;
        }

        if (string.Equals(outcome?.Trim(), "Failure", StringComparison.OrdinalIgnoreCase))
        {
            isSuccess = false;
            error = null;
            return true;
        }

        isSuccess = false;
        error = "Outcome must be either 'Success' or 'Failure'.";
        return false;
    }

    private static (T? Data, int StatusCode, string? ErrorMessage) Failure<T>(int statusCode, string message) =>
        (default, statusCode, message);

    private static PaymentResponseDto MapToDto(Payment payment) => new()
    {
        PaymentId = payment.PaymentId,
        OrderId = payment.OrderId,
        Amount = payment.Amount,
        PaymentDate = payment.PaymentDate,
        PaymentMethod = payment.PaymentMethod,
        PaymentStatus = payment.PaymentStatus
    };
}
