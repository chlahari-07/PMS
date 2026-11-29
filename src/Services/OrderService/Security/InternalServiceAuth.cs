using System.Security.Cryptography;
using System.Text;
using Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrderService.Models;

namespace OrderService.Security;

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
/// Authorization filter that restricts access to internal microservice callers providing
/// a valid X-Internal-Service-Key header or authenticated Admin JWT users.
/// Unauthenticated callers receive HTTP 401; non-Admin authenticated callers receive HTTP 403.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class InternalOrAdminAuthorizeAttribute : Attribute, IAsyncAuthorizationFilter
{
    public Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var httpContext = context.HttpContext;

        // 1. Check for valid internal service key in request headers
        if (InternalServiceAuthHelper.HasValidInternalKey(httpContext))
        {
            return Task.CompletedTask;
        }

        // 2. Check if the caller is authenticated via JWT
        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            if (httpContext.User.IsInRole(UserRoles.Admin))
            {
                return Task.CompletedTask;
            }

            context.Result = new ObjectResult(new ApiResponse<bool>
            {
                Success = false,
                Message = "Access denied: This operation requires valid internal service authorization or an Admin role."
            })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
            return Task.CompletedTask;
        }

        // 3. Neither valid internal key nor authenticated user
        context.Result = new ObjectResult(new ApiResponse<bool>
        {
            Success = false,
            Message = "Unauthorized: Valid internal service authorization or Admin JWT authentication is required."
        })
        {
            StatusCode = StatusCodes.Status401Unauthorized
        };
        return Task.CompletedTask;
    }
}

/// <summary>
/// Authorization filter that allows either a valid X-Internal-Service-Key header
/// or any authenticated JWT user (e.g. Admin or Doctor, with ownership checks enforced by the action).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class InternalOrAuthenticatedAuthorizeAttribute : Attribute, IAsyncAuthorizationFilter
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
            return Task.CompletedTask;
        }

        context.Result = new ObjectResult(new ApiResponse<bool>
        {
            Success = false,
            Message = "Unauthorized: Valid authentication token or internal service authorization is required."
        })
        {
            StatusCode = StatusCodes.Status401Unauthorized
        };
        return Task.CompletedTask;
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
