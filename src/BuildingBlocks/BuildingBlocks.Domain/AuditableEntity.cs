namespace BuildingBlocks.Domain;

/// <summary>
/// Audit and soft delete fields are filled by persistence interceptors through the interfaces,
/// so the setters are implemented explicitly and stay off the public surface of the entity.
/// </summary>
public abstract class AuditableEntity : AggregateRoot, IAuditable, ISoftDeletable
{
    public DateTime CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTime? DeletedAt { get; private set; }

    public Guid? DeletedBy { get; private set; }

    void IAuditable.SetCreated(Guid? createdBy, DateTime createdAtUtc)
    {
        CreatedBy = createdBy;
        CreatedAt = createdAtUtc;
    }

    void IAuditable.SetUpdated(Guid? updatedBy, DateTime updatedAtUtc)
    {
        UpdatedBy = updatedBy;
        UpdatedAt = updatedAtUtc;
    }

    void ISoftDeletable.MarkDeleted(Guid? deletedBy, DateTime deletedAtUtc) => MarkDeleted(deletedBy, deletedAtUtc);

    /// <summary>For aggregates whose delete is a domain operation with its own rules.</summary>
    protected void MarkDeleted(Guid? deletedBy, DateTime deletedAtUtc)
    {
        IsDeleted = true;
        DeletedBy = deletedBy;
        DeletedAt = deletedAtUtc;
    }
}
