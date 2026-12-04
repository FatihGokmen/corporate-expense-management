namespace BuildingBlocks.Domain;

public interface ISoftDeletable
{
    bool IsDeleted { get; }

    DateTime? DeletedAt { get; }

    Guid? DeletedBy { get; }

    void MarkDeleted(Guid? deletedBy, DateTime deletedAtUtc);
}
