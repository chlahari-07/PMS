using System.Security.Cryptography;
using System.Text;
using Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaymentService.Models;

namespace PaymentService.Security;

/// <summary>
/// Constants and configuration for internal service-to-service communication.
/// </summary>
public static class InternalServiceConstants
{
    public const string HeaderName = "X-Internal-Service-Key";
    public const string ConfigSection = "InternalService";
    public const string SecretKeyConfig = "InternalService:SecretKey";
}

/// <summary>
/// Shared helper for validating internal service-to-service shared keys.
/// </summary>
public static class InternalServiceAuthHelper
{
    public static bool HasValidInternalKey(HttpContext httpContext)
    {
        var configuration = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        var configuredKey = configuration[InternalServiceConstants.SecretKeyConfig];

        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            return false;
        }

        if (!httpContext.Request.Headers.TryGetValue(InternalServiceConstants.HeaderName, out var providedKey))
        {
            return false;
        }

        var providedBytes = Encoding.UTF8.GetBytes(providedKey.ToString());
        var configuredBytes = Encoding.UTF8.GetBytes(configuredKey);

        return providedBytes.Length == configuredBytes.Length &&
               CryptographicOperations.FixedTimeEquals(providedBytes, configuredBytes);
    }
}

/// <summary>
/// Authorization filter that restricts access strictly to trusted internal microservice callers
/// providing a valid X-Internal-Service-Key header. Rejects all frontend/JWT callers (Admin or Doctor).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class InternalOnlyAuthorizeAttribute : Attribute, IAsyncAuthorizationFilter
{
    public Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var httpContext = context.HttpContext;

        if (InternalServiceAuthHelper.HasValidInternalKey(httpContext))
        {
            return Task.CompletedTask;
        }

        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            context.Result = new ObjectResult(new ApiResponse<bool>
            {
                Success = false,
                Message = "Access denied: This operation is restricted to internal backend service communication."
            })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
            return Task.CompletedTask;
        }

        context.Result = new ObjectResult(new ApiResponse<bool>
        {
            Success = false,
            Message = "Unauthorized: Valid internal service authorization is required."
        })
        {
            StatusCode = StatusCodes.Status401Unauthorized
        };
        return Task.CompletedTask;
    }
}
