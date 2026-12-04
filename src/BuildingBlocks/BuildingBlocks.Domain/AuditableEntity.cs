namespace BuildingBlocks.Domain;

public abstract class AuditableEntity : AggregateRoot, IAuditable, ISoftDeletable
{
    public DateTime CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTime? DeletedAt { get; private set; }

    public Guid? DeletedBy { get; private set; }

    public void SetCreated(Guid? createdBy, DateTime createdAtUtc)
    {
        CreatedBy = createdBy;
        CreatedAt = createdAtUtc;
    }

    public void SetUpdated(Guid? updatedBy, DateTime updatedAtUtc)
    {
        UpdatedBy = updatedBy;
        UpdatedAt = updatedAtUtc;
    }

    public void MarkDeleted(Guid? deletedBy, DateTime deletedAtUtc)
    {
        IsDeleted = true;
        DeletedBy = deletedBy;
        DeletedAt = deletedAtUtc;
    }
}
