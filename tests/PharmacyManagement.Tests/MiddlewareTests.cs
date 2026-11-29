using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;
using NUnit.Framework;

namespace PharmacyManagement.Tests;

[TestFixture]
public class MiddlewareTests
{
    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception), exception));
        }
    }

    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }

    [Test]
    public async Task GlobalExceptionMiddleware_ReturnsSafeJson500_AndLogsException_AcrossAllFiveServices()
    {
        var middlewareTypes = new[]
        {
            typeof(global::AuthService.Middleware.GlobalExceptionMiddleware),
            typeof(global::InventoryService.Middleware.GlobalExceptionMiddleware),
            typeof(global::OrderService.Middleware.GlobalExceptionMiddleware),
            typeof(global::PaymentService.Middleware.GlobalExceptionMiddleware),
            typeof(global::SaleReportService.Middleware.GlobalExceptionMiddleware)
        };

        foreach (var type in middlewareTypes)
        {
            var loggerType = typeof(ListLogger<>).MakeGenericType(type);
            dynamic logger = Activator.CreateInstance(loggerType)!;

            RequestDelegate next = _ => throw new InvalidOperationException("Server=secret-db;Password=supersecret; sensitive stack");
            dynamic middleware = Activator.CreateInstance(type, next, logger)!;

            var context = new DefaultHttpContext();
            context.Request.Method = "GET";
            context.Request.Path = "/api/test-error";
            using var bodyStream = new MemoryStream();
            context.Response.Body = bodyStream;

            await middleware.InvokeAsync(context);

            Assert.That(context.Response.StatusCode, Is.EqualTo(StatusCodes.Status500InternalServerError), type.FullName);
            Assert.That(context.Response.ContentType, Does.StartWith("application/json"), type.FullName);

            bodyStream.Position = 0;
            var json = await new StreamReader(bodyStream).ReadToEndAsync();
            Assert.That(json, Does.Not.Contain("supersecret"));
            Assert.That(json, Does.Not.Contain("InvalidOperationException"));

            using var doc = JsonDocument.Parse(json);
            Assert.That(doc.RootElement.GetProperty("success").GetBoolean(), Is.False);
            Assert.That(doc.RootElement.GetProperty("message").GetString(), Is.Not.Empty);

            var entries = (List<(LogLevel Level, string Message, Exception? Exception)>)logger.Entries;
            Assert.That(entries.Any(e => e.Level == LogLevel.Error && e.Exception is InvalidOperationException), Is.True);
        }
    }

    [Test]
    public void GlobalExceptionMiddleware_WhenResponseAlreadyStarted_LogsAndRethrowsWithoutWritingBody()
    {
        var logger = new ListLogger<global::AuthService.Middleware.GlobalExceptionMiddleware>();
        RequestDelegate next = _ => throw new Exception("Late failure");
        var middleware = new global::AuthService.Middleware.GlobalExceptionMiddleware(next, logger);

        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
        context.Request.Method = "POST";
        context.Request.Path = "/api/auth/login";

        Assert.ThrowsAsync<Exception>(async () => await middleware.InvokeAsync(context));
        Assert.That(logger.Entries.Any(e => e.Level == LogLevel.Error), Is.True);
        Assert.That(logger.Entries.Any(e => e.Level == LogLevel.Warning), Is.True);
    }

    [Test]
    public async Task GlobalExceptionMiddleware_PreservesExpectedClientErrorStatusCodes()
    {
        var logger = new ListLogger<global::OrderService.Middleware.GlobalExceptionMiddleware>();
        foreach (var statusCode in new[] { 400, 401, 403, 404 })
        {
            RequestDelegate next = async ctx =>
            {
                ctx.Response.StatusCode = statusCode;
                await ctx.Response.WriteAsync("{\"success\":false}");
            };

            var middleware = new global::OrderService.Middleware.GlobalExceptionMiddleware(next, logger);
            var context = new DefaultHttpContext();
            using var ms = new MemoryStream();
            context.Response.Body = ms;

            await middleware.InvokeAsync(context);

            Assert.That(context.Response.StatusCode, Is.EqualTo(statusCode));
            Assert.That(logger.Entries, Is.Empty);
        }
    }

    [Test]
    public async Task RequestLoggingMiddleware_LogsMethodPathStatusAndElapsed_WithoutSensitiveHeadersOrBodies()
    {
        var logger = new ListLogger<global::PaymentService.Middleware.RequestLoggingMiddleware>();
        var exceptionLogger = new ListLogger<global::PaymentService.Middleware.GlobalExceptionMiddleware>();

        RequestDelegate terminal = async ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status200OK;
            await ctx.Response.WriteAsync("{\"secretBodyValue\":\"do-not-log\"}");
        };

        var loggingMiddleware = new global::PaymentService.Middleware.RequestLoggingMiddleware(terminal, logger);

        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Path = "/api/payments/simulate";
        context.Request.Headers.Authorization = "Bearer secret.jwt.token";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{\"password\":\"MySecretPassword!\"}"));
        context.Response.Body = new MemoryStream();

        await loggingMiddleware.InvokeAsync(context);

        Assert.That(logger.Entries.Count, Is.EqualTo(2));
        Assert.That(logger.Entries[0].Message, Does.Contain("POST").And.Contain("/api/payments/simulate"));
        Assert.That(logger.Entries[1].Message, Does.Contain("POST").And.Contain("/api/payments/simulate").And.Contain("200").And.Contain("ms"));

        var combinedLogs = string.Join("\n", logger.Entries.Select(e => e.Message));
        Assert.That(combinedLogs, Does.Not.Contain("secret.jwt.token"));
        Assert.That(combinedLogs, Does.Not.Contain("MySecretPassword!"));
        Assert.That(combinedLogs, Does.Not.Contain("do-not-log"));

        // Verify pipeline integration: RequestLoggingMiddleware captures 500 produced by GlobalExceptionMiddleware
        logger.Entries.Clear();
        var exceptionMiddleware = new global::PaymentService.Middleware.GlobalExceptionMiddleware(
            _ => throw new Exception("Boom"),
            exceptionLogger);
        var pipelineLogging = new global::PaymentService.Middleware.RequestLoggingMiddleware(
            ctx => exceptionMiddleware.InvokeAsync(ctx),
            logger);

        var errContext = new DefaultHttpContext();
        errContext.Request.Method = "GET";
        errContext.Request.Path = "/api/payments/boom";
        errContext.Response.Body = new MemoryStream();

        await pipelineLogging.InvokeAsync(errContext);

        Assert.That(errContext.Response.StatusCode, Is.EqualTo(StatusCodes.Status500InternalServerError));
        Assert.That(logger.Entries.Count, Is.EqualTo(2));
        Assert.That(logger.Entries[1].Message, Does.Contain("500").And.Contain("GET").And.Contain("/api/payments/boom"));
    }
}
