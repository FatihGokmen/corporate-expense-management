namespace BuildingBlocks.Domain;

/// <summary>
/// Marks data that belongs to a single tenant. Queries are filtered by tenant automatically.
/// </summary>
public interface ITenantScoped
{
    Guid TenantId { get; }

    void AssignTenant(Guid tenantId);
}
