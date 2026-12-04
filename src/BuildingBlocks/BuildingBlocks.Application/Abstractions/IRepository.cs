using System.Linq.Expressions;
using BuildingBlocks.Domain;

namespace BuildingBlocks.Application.Abstractions;

/// <summary>
/// Generic repository for aggregate roots. Tenant and soft-delete filtering is applied by the
/// persistence layer, so implementations never return data of another tenant or deleted rows.
/// </summary>
public interface IRepository<T>
    where T : AggregateRoot
{
    Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(T entity, CancellationToken cancellationToken);

    /// <summary>Marks the aggregate as deleted. Deletion is always soft.</summary>
    void Remove(T entity);

    Task<bool> ExistsAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken);
}
