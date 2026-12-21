using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OrderService.Models;
using OrderService.Security;

namespace OrderService.Services;

public record PaymentCancelResult(
    bool IsSuccess,
    bool IsAlreadyPaidConflict,
    bool IsServiceUnavailable,
    string? ErrorMessage);

public interface IPaymentServiceClient
{
    Task<PaymentCancelResult> CancelOrderPaymentsAsync(int orderId, CancellationToken cancellationToken = default);
}

public class PaymentServiceClient : IPaymentServiceClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<PaymentServiceClient> _logger;

    public PaymentServiceClient(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<PaymentServiceClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;

        var internalKey = configuration[InternalServiceConstants.SecretKeyConfig] ?? string.Empty;
        if (!string.IsNullOrEmpty(internalKey) && !_httpClient.DefaultRequestHeaders.Contains(InternalServiceConstants.HeaderName))
        {
            _httpClient.DefaultRequestHeaders.Add(InternalServiceConstants.HeaderName, internalKey);
        }
    }

    public async Task<PaymentCancelResult> CancelOrderPaymentsAsync(int orderId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.PostAsync($"/api/payments/internal/order/{orderId}/cancel", null, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return new PaymentCancelResult(true, false, false, null);
            }

            string? errorMsg = null;
            try
            {
                using var doc = await JsonDocument.ParseAsync(
                    await response.Content.ReadAsStreamAsync(cancellationToken),
                    cancellationToken: cancellationToken);
                if (doc.RootElement.TryGetProperty("message", out var msgProp))
                {
                    errorMsg = msgProp.GetString();
                }
            }
            catch
            {
                // Ignore parse fallback
            }

            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                return new PaymentCancelResult(false, true, false,
                    errorMsg ?? $"Payment for Order {orderId} has already succeeded and cannot be cancelled.");
            }

            return new PaymentCancelResult(false, false, (int)response.StatusCode >= 500,
                errorMsg ?? $"PaymentService returned HTTP {(int)response.StatusCode} during payment cancellation.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to contact PaymentService while cancelling order {OrderId}.", orderId);
            return new PaymentCancelResult(false, false, true,
                "PaymentService is currently unavailable to verify or cancel active payment attempts.");
        }
    }
}
