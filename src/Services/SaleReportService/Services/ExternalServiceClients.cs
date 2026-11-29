using System.Net.Http.Json;
using Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SaleReportService.DTOs;
using SaleReportService.Models;
using SaleReportService.Security;

namespace SaleReportService.Services;

public record ExternalDataResult<T>(bool IsSuccess, T? Data, string? ErrorMessage);

public interface IOrderDataClient
{
    Task<ExternalDataResult<List<InterServiceOrderDetailsDto>>> GetAllOrdersAsync(CancellationToken cancellationToken = default);
}

public interface IInventoryDataClient
{
    Task<ExternalDataResult<List<InterServiceInventoryDto>>> GetAllInventoryAsync(CancellationToken cancellationToken = default);
}

public interface IPaymentDataClient
{
    Task<ExternalDataResult<List<InterServicePaymentDto>>> GetAllPaymentsAsync(CancellationToken cancellationToken = default);
}

public class OrderDataClient : IOrderDataClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<OrderDataClient> _logger;

    public OrderDataClient(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<OrderDataClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;

        var internalKey = configuration[InternalServiceConstants.SecretKeyConfig] ?? string.Empty;
        if (!string.IsNullOrEmpty(internalKey) && !_httpClient.DefaultRequestHeaders.Contains(InternalServiceConstants.HeaderName))
        {
            _httpClient.DefaultRequestHeaders.Add(InternalServiceConstants.HeaderName, internalKey);
        }
    }

    public async Task<ExternalDataResult<List<InterServiceOrderDetailsDto>>> GetAllOrdersAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("/api/orders", cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("OrderService returned status {StatusCode} when fetching orders. Body: {Body}",
                    response.StatusCode, body);
                return new ExternalDataResult<List<InterServiceOrderDetailsDto>>(
                    false,
                    null,
                    $"OrderService returned HTTP {(int)response.StatusCode} while retrieving orders.");
            }

            var ordersResult = await response.Content.ReadFromJsonAsync<ApiResponse<List<InterServiceOrderDetailsDto>>>(cancellationToken: cancellationToken);
            if (ordersResult == null || !ordersResult.Success || ordersResult.Data == null)
            {
                return new ExternalDataResult<List<InterServiceOrderDetailsDto>>(
                    false,
                    null,
                    ordersResult?.Message ?? "OrderService returned an invalid response.");
            }

            return new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, ordersResult.Data, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to connect to OrderService to retrieve orders for sales reporting.");
            return new ExternalDataResult<List<InterServiceOrderDetailsDto>>(
                false,
                null,
                "OrderService is currently unavailable.");
        }
    }
}

public class InventoryDataClient : IInventoryDataClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<InventoryDataClient> _logger;

    public InventoryDataClient(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<InventoryDataClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;

        var internalKey = configuration[InternalServiceConstants.SecretKeyConfig] ?? string.Empty;
        if (!string.IsNullOrEmpty(internalKey) && !_httpClient.DefaultRequestHeaders.Contains(InternalServiceConstants.HeaderName))
        {
            _httpClient.DefaultRequestHeaders.Add(InternalServiceConstants.HeaderName, internalKey);
        }
    }

    public async Task<ExternalDataResult<List<InterServiceInventoryDto>>> GetAllInventoryAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("/api/inventory", cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("InventoryService returned status {StatusCode} when fetching inventory records. Body: {Body}",
                    response.StatusCode, body);
                return new ExternalDataResult<List<InterServiceInventoryDto>>(
                    false,
                    null,
                    $"InventoryService returned HTTP {(int)response.StatusCode} while retrieving purchase cost records.");
            }

            var inventoryResult = await response.Content.ReadFromJsonAsync<ApiResponse<List<InterServiceInventoryDto>>>(cancellationToken: cancellationToken);
            if (inventoryResult == null || !inventoryResult.Success || inventoryResult.Data == null)
            {
                return new ExternalDataResult<List<InterServiceInventoryDto>>(
                    false,
                    null,
                    inventoryResult?.Message ?? "InventoryService returned an invalid response.");
            }

            return new ExternalDataResult<List<InterServiceInventoryDto>>(true, inventoryResult.Data, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to connect to InventoryService to retrieve purchase cost records.");
            return new ExternalDataResult<List<InterServiceInventoryDto>>(
                false,
                null,
                "InventoryService is currently unavailable.");
        }
    }
}

public class PaymentDataClient : IPaymentDataClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<PaymentDataClient> _logger;

    public PaymentDataClient(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<PaymentDataClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;

        var internalKey = configuration[InternalServiceConstants.SecretKeyConfig] ?? string.Empty;
        if (!string.IsNullOrEmpty(internalKey) && !_httpClient.DefaultRequestHeaders.Contains(InternalServiceConstants.HeaderName))
        {
            _httpClient.DefaultRequestHeaders.Add(InternalServiceConstants.HeaderName, internalKey);
        }
    }

    public async Task<ExternalDataResult<List<InterServicePaymentDto>>> GetAllPaymentsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("/api/payments/internal", cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("PaymentService returned status {StatusCode} when fetching payment records. Body: {Body}",
                    response.StatusCode, body);
                return new ExternalDataResult<List<InterServicePaymentDto>>(
                    false,
                    null,
                    $"PaymentService returned HTTP {(int)response.StatusCode} while retrieving payment records.");
            }

            var paymentsResult = await response.Content.ReadFromJsonAsync<ApiResponse<List<InterServicePaymentDto>>>(cancellationToken: cancellationToken);
            if (paymentsResult == null || !paymentsResult.Success || paymentsResult.Data == null)
            {
                return new ExternalDataResult<List<InterServicePaymentDto>>(
                    false,
                    null,
                    paymentsResult?.Message ?? "PaymentService returned an invalid response.");
            }

            return new ExternalDataResult<List<InterServicePaymentDto>>(true, paymentsResult.Data, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to connect to PaymentService to retrieve payment records.");
            return new ExternalDataResult<List<InterServicePaymentDto>>(
                false,
                null,
                "PaymentService is currently unavailable.");
        }
    }
}
