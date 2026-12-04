using Identity.Domain.Tenants;

namespace Identity.Application.Abstractions;

public interface ITenantRepository
{
    Task<Tenant?> GetByCodeAsync(string code, CancellationToken cancellationToken);

    Task<Tenant?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
}
