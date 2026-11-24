using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PharmacyManagement.Common.Models;

namespace PharmacyManagement.Common.Security;

/// <summary>
/// Constants and configuration for internal service-to-service communication.
/// </summary>
public static class InternalServiceConstants
{
    public const string HeaderName = "X-Internal-Service-Key";
    public const string ConfigSection = "InternalService";
    public const string SecretKeyConfig = "InternalService:SecretKey";
    public const string IsInternalCallItemKey = "IsInternalServiceCall";

    public static bool IsValidInternalKey(HttpContext httpContext, IConfiguration configuration)
    {
        var configuredKey = configuration[SecretKeyConfig];
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            return false;
        }

        if (!httpContext.Request.Headers.TryGetValue(HeaderName, out var providedKey))
        {
            return false;
        }

        var providedBytes = Encoding.UTF8.GetBytes(providedKey.ToString());
        var configuredBytes = Encoding.UTF8.GetBytes(configuredKey);

        return providedBytes.Length == configuredBytes.Length &&
               CryptographicOperations.FixedTimeEquals(providedBytes, configuredBytes);
    }

    public static void ValidateInternalServiceKeyConfigured(IConfiguration configuration)
    {
        var secretKey = configuration[SecretKeyConfig];
        if (string.IsNullOrWhiteSpace(secretKey) || secretKey.Length < 16)
        {
            throw new InvalidOperationException(
                "InternalService:SecretKey is missing or too short (minimum 16 characters required). " +
                "Please configure 'InternalService:SecretKey' via User Secrets or Environment Variables.");
        }
    }
}

/// <summary>
/// Action filter that restricts access to internal microservice callers providing
/// a valid X-Internal-Service-Key header or authenticated Admin JWT users.
/// Anonymous calls without a valid key are rejected with HTTP 401; authenticated non-Admins receive HTTP 403.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class InternalOrAdminAuthorizeAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var httpContext = context.HttpContext;
        var configuration = httpContext.RequestServices.GetRequiredService<IConfiguration>();

        // 1. Check for valid internal service key in request headers
        if (InternalServiceConstants.IsValidInternalKey(httpContext, configuration))
        {
            httpContext.Items[InternalServiceConstants.IsInternalCallItemKey] = true;
            await next();
            return;
        }

        // 2. Check if the caller is an authenticated Admin user via JWT
        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            if (httpContext.User.IsInRole(UserRoles.Admin))
            {
                await next();
                return;
            }

            context.Result = new ObjectResult(ApiResponse<bool>.FailureResult(
                "Access denied: This operation requires an Admin role."))
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
            return;
        }

        // 3. Unauthenticated without a valid internal service key
        context.Result = new ObjectResult(ApiResponse<bool>.FailureResult(
            "Unauthorized: Valid JWT token or internal service key is required."))
        {
            StatusCode = StatusCodes.Status401Unauthorized
        };
    }
}

/// <summary>
/// Action filter that allows access to internal microservice callers providing
/// a valid X-Internal-Service-Key header OR any authenticated JWT user (e.g. Doctor or Admin).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class InternalOrAuthenticatedAuthorizeAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var httpContext = context.HttpContext;
        var configuration = httpContext.RequestServices.GetRequiredService<IConfiguration>();

        if (InternalServiceConstants.IsValidInternalKey(httpContext, configuration))
        {
            httpContext.Items[InternalServiceConstants.IsInternalCallItemKey] = true;
            await next();
            return;
        }

        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            await next();
            return;
        }

        context.Result = new ObjectResult(ApiResponse<bool>.FailureResult(
            "Unauthorized: Valid JWT token or internal service key is required."))
        {
            StatusCode = StatusCodes.Status401Unauthorized
        };
    }
}
