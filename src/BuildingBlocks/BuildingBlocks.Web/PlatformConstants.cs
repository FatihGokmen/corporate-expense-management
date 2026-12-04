namespace BuildingBlocks.Web;

public static class PlatformHeaders
{
    public const string CorrelationId = "X-Correlation-ID";

    /// <summary>Accepted only from internal service tokens; ignored for user tokens.</summary>
    public const string TenantId = "X-Tenant-Id";
}

public static class PlatformClaims
{
    public const string Subject = "sub";
    public const string TenantId = "tenant_id";
    public const string Role = "role";
    public const string Name = "name";
    public const string Scope = "scope";
}

public static class PlatformScopes
{
    public const string ExpenseApi = "expense.api";
    public const string ExpenseInternal = "expense.internal";
    public const string IdentityApi = "identity.api";
}
