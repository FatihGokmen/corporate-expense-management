namespace BuildingBlocks.Web;

public static class PlatformHeaders
{
    public const string CorrelationId = "X-Correlation-ID";

    /// <summary>Accepted only from internal service tokens; ignored for user tokens.</summary>
    public const string TenantId = "X-Tenant-Id";
}
