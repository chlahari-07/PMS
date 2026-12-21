namespace SaleReportService.Security;

/// <summary>
/// Constants and configuration for internal service-to-service communication.
/// </summary>
public static class InternalServiceConstants
{
    public const string HeaderName = "X-Internal-Service-Key";
    public const string ConfigSection = "InternalService";
    public const string SecretKeyConfig = "InternalService:SecretKey";
}
