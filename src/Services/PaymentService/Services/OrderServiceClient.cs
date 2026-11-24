using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PaymentService.DTOs;
using PharmacyManagement.Common.Models;
using PharmacyManagement.Common.Security;

namespace PaymentService.Services;

public interface IOrderServiceClient
{
    Task<OrderLookupResult> GetOrderForValidationAsync(int orderId, CancellationToken cancellationToken = default);
    Task<bool> UpdateOrderStatusToVerifiedAsync(int orderId, CancellationToken cancellationToken = default);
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
                return new OrderLookupResult
                {
                    Found = false,
                    ServiceUnavailable = false,
                    ErrorMessage = $"Order {orderId} does not exist."
                };
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("OrderService returned unsuccessful status code {StatusCode} for order {OrderId}.",
                    response.StatusCode, orderId);
                return new OrderLookupResult
                {
                    Found = false,
                    ServiceUnavailable = true,
                    ErrorMessage = $"OrderService returned HTTP {(int)response.StatusCode} while validating order {orderId}."
                };
            }

            var apiResult = await response.Content.ReadFromJsonAsync<ApiResponse<OrderValidationResultDto>>(cancellationToken: cancellationToken);
            if (apiResult == null || !apiResult.Success || apiResult.Data == null)
            {
                return new OrderLookupResult
                {
                    Found = false,
                    ServiceUnavailable = true,
                    ErrorMessage = apiResult?.Message ?? "Invalid response from OrderService."
                };
            }

            return new OrderLookupResult
            {
                Found = true,
                ServiceUnavailable = false,
                Order = apiResult.Data
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to contact OrderService to validate order {OrderId}.", orderId);
            return new OrderLookupResult
            {
                Found = false,
                ServiceUnavailable = true,
                ErrorMessage = "OrderService is currently unavailable."
            };
        }
    }

    public async Task<bool> UpdateOrderStatusToVerifiedAsync(int orderId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.PutAsync($"/api/orders/{orderId}/verify", null, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("OrderService verify order {OrderId} returned {StatusCode}: {Body}",
                    orderId, response.StatusCode, body);
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to notify OrderService of verified order {OrderId}.", orderId);
            return false;
        }
    }
}
