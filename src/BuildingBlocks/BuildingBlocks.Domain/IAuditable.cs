namespace BuildingBlocks.Domain;

public interface IAuditable
{
    DateTime CreatedAt { get; }

    Guid? CreatedBy { get; }

    DateTime? UpdatedAt { get; }

    Guid? UpdatedBy { get; }

    void SetCreated(Guid? createdBy, DateTime createdAtUtc);

    void SetUpdated(Guid? updatedBy, DateTime updatedAtUtc);
}
