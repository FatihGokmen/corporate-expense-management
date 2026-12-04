namespace BuildingBlocks.Domain;

public abstract class TenantEntity : AuditableEntity, ITenantScoped
{
    public Guid TenantId { get; private set; }

    public void AssignTenant(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant id cannot be empty.", nameof(tenantId));
        }

        if (TenantId != Guid.Empty && TenantId != tenantId)
        {
            throw new InvalidOperationException("An entity cannot be moved to another tenant.");
        }

        TenantId = tenantId;
    }
}
