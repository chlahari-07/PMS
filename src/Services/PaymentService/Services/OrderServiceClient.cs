using System.Net;
using System.Net.Http.Json;
using Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PaymentService.DTOs;
using PaymentService.Models;
using PaymentService.Security;

namespace PaymentService.Services;

public record OrderLookupResult(
    bool IsSuccess,
    bool IsNotFound,
    bool IsServiceUnavailable,
    OrderValidationResultDto? Order,
    string? ErrorMessage);

public record DoctorOrderIdsResult(
    bool IsSuccess,
    bool IsServiceUnavailable,
    List<int> OrderIds,
    string? ErrorMessage);

public record OrderVerificationResult(
    bool IsSuccess,
    bool IsCancelledOrder,
    bool IsServiceUnavailable,
    string? ErrorMessage);

public interface IOrderServiceClient
{
    Task<OrderLookupResult> GetOrderForValidationAsync(int orderId, CancellationToken cancellationToken = default);
    Task<DoctorOrderIdsResult> GetOrderIdsForDoctorAsync(int doctorId, CancellationToken cancellationToken = default);
    Task<OrderVerificationResult> ConfirmOrderPaymentAsync(int orderId, CancellationToken cancellationToken = default);
    Task<OrderVerificationResult> SyncPaymentStatusAsync(int orderId, string paymentStatus, CancellationToken cancellationToken = default);
}

public class OrderServiceClient : IOrderServiceClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<OrderServiceClient> _logger;
    private readonly string _internalKey;

    public OrderServiceClient(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<OrderServiceClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        _internalKey = configuration[InternalServiceConstants.SecretKeyConfig] ?? string.Empty;

        if (!string.IsNullOrEmpty(_internalKey) && !_httpClient.DefaultRequestHeaders.Contains(InternalServiceConstants.HeaderName))
        {
            _httpClient.DefaultRequestHeaders.Add(InternalServiceConstants.HeaderName, _internalKey);
        }
    }

    public async Task<OrderLookupResult> GetOrderForValidationAsync(int orderId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync($"/api/orders/{orderId}", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new OrderLookupResult(false, true, false, null, $"Order {orderId} was not found.");
            }

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("OrderService returned status {StatusCode} for order {OrderId}. Body: {Body}",
                    response.StatusCode, orderId, body);
                return new OrderLookupResult(false, false, true, null,
                    $"OrderService returned HTTP {(int)response.StatusCode} while retrieving order {orderId}.");
            }

            var apiResult = await response.Content.ReadFromJsonAsync<ApiResponse<OrderValidationResultDto>>(cancellationToken: cancellationToken);
            if (apiResult?.Success != true || apiResult.Data == null)
            {
                return new OrderLookupResult(false, true, false, null, apiResult?.Message ?? $"Order {orderId} was not found.");
            }

            return new OrderLookupResult(true, false, false, apiResult.Data, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to contact OrderService to validate order {OrderId}.", orderId);
            return new OrderLookupResult(false, false, true, null, "OrderService is currently unavailable.");
        }
    }

    public async Task<DoctorOrderIdsResult> GetOrderIdsForDoctorAsync(int doctorId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("/api/orders", cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return new DoctorOrderIdsResult(false, true, new List<int>(),
                    $"OrderService returned HTTP {(int)response.StatusCode} while retrieving doctor orders.");
            }

            var apiResult = await response.Content.ReadFromJsonAsync<ApiResponse<List<OrderValidationResultDto>>>(cancellationToken: cancellationToken);
            if (apiResult?.Success != true || apiResult.Data == null)
            {
                return new DoctorOrderIdsResult(false, true, new List<int>(),
                    apiResult?.Message ?? "OrderService returned an invalid order list.");
            }

            var orderIds = apiResult.Data
                .Where(o => o.DoctorID == doctorId)
                .Select(o => o.OrderId)
                .Distinct()
                .ToList();

            return new DoctorOrderIdsResult(true, false, orderIds, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to contact OrderService to retrieve orders for DoctorId {DoctorId}.", doctorId);
            return new DoctorOrderIdsResult(false, true, new List<int>(), "OrderService is currently unavailable.");
        }
    }

    public async Task<OrderVerificationResult> ConfirmOrderPaymentAsync(int orderId, CancellationToken cancellationToken = default)
    {
        try
        {
            var payload = new { PaymentStatus = PaymentStatuses.Successful };
            var response = await _httpClient.PutAsJsonAsync($"/api/orders/{orderId}/confirm-payment", payload, cancellationToken);
            return await ParseSyncResponseAsync(orderId, response, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to notify OrderService of confirmed payment for order {OrderId}.", orderId);
            return new OrderVerificationResult(false, false, true, "OrderService is currently unavailable during order verification.");
        }
    }

    public async Task<OrderVerificationResult> SyncPaymentStatusAsync(
        int orderId,
        string paymentStatus,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var payload = new { PaymentStatus = paymentStatus };
            var response = await _httpClient.PutAsJsonAsync($"/api/orders/{orderId}/payment-status", payload, cancellationToken);
            return await ParseSyncResponseAsync(orderId, response, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to sync PaymentStatus {PaymentStatus} with OrderService for order {OrderId}.", paymentStatus, orderId);
            return new OrderVerificationResult(false, false, true, "OrderService is currently unavailable during payment status sync.");
        }
    }

    private async Task<OrderVerificationResult> ParseSyncResponseAsync(
        int orderId,
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return new OrderVerificationResult(true, false, false, null);
        }

        string? parsedMessage = null;
        bool wasCancelled = false;

        try
        {
            var errResult = await response.Content.ReadFromJsonAsync<ApiResponse<OrderPaymentSyncResultDto>>(cancellationToken: cancellationToken);
            parsedMessage = errResult?.Message;
            wasCancelled = errResult?.Data?.WasCancelled == true;
        }
        catch
        {
            // Ignore JSON parse fallback
        }

        bool unavailable = (int)response.StatusCode >= 500 ||
                           response.StatusCode == HttpStatusCode.Unauthorized ||
                           response.StatusCode == HttpStatusCode.Forbidden;

        _logger.LogWarning("OrderService sync for order {OrderId} returned {StatusCode}. WasCancelled: {WasCancelled}. Message: {Message}",
            orderId, response.StatusCode, wasCancelled, parsedMessage);

        return new OrderVerificationResult(
            false,
            wasCancelled,
            unavailable,
            parsedMessage ?? $"OrderService returned HTTP {(int)response.StatusCode}.");
    }
}
