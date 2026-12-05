namespace BuildingBlocks.Domain;

public abstract class TenantEntity : AuditableEntity, ITenantScoped
{
    public Guid TenantId { get; private set; }

    public void AssignTenant(Guid tenantId)
    {
        TenantId = TenantAssignment.Validate(TenantId, tenantId);
        OnTenantAssigned(TenantId);
    }

    /// <summary>Lets an aggregate pass its tenant on to the children it already holds.</summary>
    protected virtual void OnTenantAssigned(Guid tenantId)
    {
    }
}
