namespace BuildingBlocks.Application.Abstractions;

public interface ITenantContext
{
    Guid? TenantId { get; }

    /// <summary>The current tenant; throws when the request has no tenant.</summary>
    Guid RequiredTenantId { get; }
}

/// <summary>
/// Sets the tenant for work that does not come from an HTTP request (message consumers, login, seeding).
/// </summary>
public interface ITenantContextSetter
{
    void SetTenant(Guid tenantId);
}
