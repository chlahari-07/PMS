using System.Diagnostics;

namespace SaleReportService.Middleware;

/// <summary>
/// Logs incoming HTTP requests and their completed status code and execution time
/// without logging headers, tokens, or request/response bodies.
/// </summary>
public class RequestLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestLoggingMiddleware> _logger;

    public RequestLoggingMiddleware(
        RequestDelegate next,
        ILogger<RequestLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        var path = context.Request.Path.Value ?? "/";

        _logger.LogInformation("Incoming HTTP request: {Method} {Path}", method, path);

        var startTimestamp = Stopwatch.GetTimestamp();
        try
        {
            await _next(context);
        }
        finally
        {
            var elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.LogInformation(
                "Completed HTTP request: {Method} {Path} responded {StatusCode} in {ElapsedMs:F2} ms",
                method,
                path,
                context.Response.StatusCode,
                elapsedMs);
        }
    }
}
