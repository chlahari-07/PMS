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

            var orders = await response.Content.ReadFromJsonAsync<List<InterServiceOrderDetailsDto>>(cancellationToken: cancellationToken);
            if (orders == null)
            {
                return new ExternalDataResult<List<InterServiceOrderDetailsDto>>(
                    false,
                    null,
                    "OrderService returned an invalid response.");
            }

            return new ExternalDataResult<List<InterServiceOrderDetailsDto>>(true, orders, null);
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

            var inventory = await response.Content.ReadFromJsonAsync<List<InterServiceInventoryDto>>(cancellationToken: cancellationToken);
            if (inventory == null)
            {
                return new ExternalDataResult<List<InterServiceInventoryDto>>(
                    false,
                    null,
                    "InventoryService returned an invalid response.");
            }

            return new ExternalDataResult<List<InterServiceInventoryDto>>(true, inventory, null);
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

            var payments = await response.Content.ReadFromJsonAsync<List<InterServicePaymentDto>>(cancellationToken: cancellationToken);
            if (payments == null)
            {
                return new ExternalDataResult<List<InterServicePaymentDto>>(
                    false,
                    null,
                    "PaymentService returned an invalid response.");
            }

            return new ExternalDataResult<List<InterServicePaymentDto>>(true, payments, null);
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
