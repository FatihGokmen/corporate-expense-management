namespace BuildingBlocks.Application.Abstractions;

public interface IUnitOfWork
{
    /// <summary>Persists all pending changes in a single transaction.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
