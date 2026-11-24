using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PharmacyManagement.Common.Models;
using PharmacyManagement.Common.Security;
using SaleReportService.DTOs;

namespace SaleReportService.Services;

public interface IOrderReportClient
{
    Task<(bool Success, List<InterServiceOrderDetailsDto> Orders, string? ErrorMessage)> GetAllOrdersAsync(
        CancellationToken cancellationToken = default);
}

public interface IInventoryReportClient
{
    Task<(bool Success, List<InterServiceInventoryRecordDto> Records, string? ErrorMessage)> GetInventoryRecordsAsync(
        CancellationToken cancellationToken = default);
}

public class OrderReportClient : IOrderReportClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<OrderReportClient> _logger;

    public OrderReportClient(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<OrderReportClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;

        var internalKey = configuration[InternalServiceConstants.SecretKeyConfig] ?? string.Empty;
        if (!string.IsNullOrEmpty(internalKey) && !_httpClient.DefaultRequestHeaders.Contains(InternalServiceConstants.HeaderName))
        {
            _httpClient.DefaultRequestHeaders.Add(InternalServiceConstants.HeaderName, internalKey);
        }
    }

    public async Task<(bool Success, List<InterServiceOrderDetailsDto> Orders, string? ErrorMessage)> GetAllOrdersAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("/api/orders", cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("OrderService returned status code {StatusCode} when fetching orders for reports.", response.StatusCode);
                return (false, new List<InterServiceOrderDetailsDto>(),
                    $"OrderService returned HTTP {(int)response.StatusCode} while retrieving orders.");
            }

            var ordersResult = await response.Content.ReadFromJsonAsync<ApiResponse<List<InterServiceOrderDetailsDto>>>(
                cancellationToken: cancellationToken);

            if (ordersResult == null || !ordersResult.Success)
            {
                return (false, new List<InterServiceOrderDetailsDto>(),
                    ordersResult?.Message ?? "OrderService returned an invalid order payload.");
            }

            return (true, ordersResult.Data ?? new List<InterServiceOrderDetailsDto>(), null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to connect to OrderService to retrieve genuine order records for sales reporting.");
            return (false, new List<InterServiceOrderDetailsDto>(), "OrderService is currently unavailable.");
        }
    }
}

public class InventoryReportClient : IInventoryReportClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<InventoryReportClient> _logger;

    public InventoryReportClient(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<InventoryReportClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;

        var internalKey = configuration[InternalServiceConstants.SecretKeyConfig] ?? string.Empty;
        if (!string.IsNullOrEmpty(internalKey) && !_httpClient.DefaultRequestHeaders.Contains(InternalServiceConstants.HeaderName))
        {
            _httpClient.DefaultRequestHeaders.Add(InternalServiceConstants.HeaderName, internalKey);
        }
    }

    public async Task<(bool Success, List<InterServiceInventoryRecordDto> Records, string? ErrorMessage)> GetInventoryRecordsAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("/api/inventory", cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("InventoryService returned status code {StatusCode} when fetching purchase costs.", response.StatusCode);
                return (false, new List<InterServiceInventoryRecordDto>(),
                    $"InventoryService returned HTTP {(int)response.StatusCode} while retrieving purchase cost records.");
            }

            var result = await response.Content.ReadFromJsonAsync<ApiResponse<List<InterServiceInventoryRecordDto>>>(
                cancellationToken: cancellationToken);

            if (result == null || !result.Success)
            {
                return (false, new List<InterServiceInventoryRecordDto>(),
                    result?.Message ?? "InventoryService returned an invalid inventory payload.");
            }

            return (true, result.Data ?? new List<InterServiceInventoryRecordDto>(), null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to connect to InventoryService to retrieve purchase cost records.");
            return (false, new List<InterServiceInventoryRecordDto>(), "InventoryService is currently unavailable.");
        }
    }
}
