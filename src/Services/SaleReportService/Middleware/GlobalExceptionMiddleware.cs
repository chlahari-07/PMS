using System.Text.Json;
using Common;

namespace SaleReportService.Middleware;

/// <summary>
/// Catches unexpected, unhandled exceptions in the HTTP request pipeline, logs them,
/// and returns a consistent, safe JSON 500 response.
/// </summary>
public class GlobalExceptionMiddleware
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(
        RequestDelegate next,
        ILogger<GlobalExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Unhandled exception occurred while processing {Method} {Path}.",
                context.Request.Method,
                context.Request.Path.Value);

            if (context.Response.HasStarted)
            {
                _logger.LogWarning(
                    "Response has already started for {Method} {Path}; skipping error response body.",
                    context.Request.Method,
                    context.Request.Path.Value);
                throw;
            }

            await WriteErrorResponseAsync(context);
        }
    }

    private static async Task WriteErrorResponseAsync(HttpContext context)
    {
        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json";

        var errorResponse = ApiResponse<object?>.FailureResult(
            "An unexpected internal server error occurred. Please try again later.");

        var json = JsonSerializer.Serialize(errorResponse, JsonOptions);
        await context.Response.WriteAsync(json);
    }
}
