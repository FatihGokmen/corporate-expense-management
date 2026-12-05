namespace BuildingBlocks.Domain;

/// <summary>
/// A part of an aggregate that has its own table. It carries the tenant of its aggregate, so the tenant filter
/// applies to the table itself, and it is soft deleted like the aggregate: removing it only marks it.
/// The aggregate decides when a child is removed; the deletion time and user are filled in on save.
/// </summary>
public abstract class TenantChildEntity : Entity, ITenantScoped, ISoftDeletable
{
    public Guid TenantId { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTime? DeletedAt { get; private set; }

    public Guid? DeletedBy { get; private set; }

    public void AssignTenant(Guid tenantId) => TenantId = TenantAssignment.Validate(TenantId, tenantId);

    void ISoftDeletable.MarkDeleted(Guid? deletedBy, DateTime deletedAtUtc)
    {
        IsDeleted = true;
        DeletedBy = deletedBy;
        DeletedAt = deletedAtUtc;
    }

    protected void MarkRemoved() => IsDeleted = true;

    protected void Restore()
    {
        IsDeleted = false;
        DeletedBy = null;
        DeletedAt = null;
    }
}
