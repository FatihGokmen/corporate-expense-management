using Duende.IdentityServer.Models;
using Duende.IdentityServer.Stores;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Security.Grants;

internal sealed class PersistedGrantStore(IdentityDbContext context) : IPersistedGrantStore
{
    public async Task StoreAsync(PersistedGrant grant, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(grant);

        var existing = await context.PersistedGrants.FirstOrDefaultAsync(g => g.Key == grant.Key, ct);
        if (existing is null)
        {
            context.PersistedGrants.Add(Copy(grant));
        }
        else
        {
            context.Entry(existing).CurrentValues.SetValues(grant);
        }

        await context.SaveChangesAsync(ct);
    }

    public Task<PersistedGrant?> GetAsync(string key, CancellationToken ct) =>
        context.PersistedGrants.AsNoTracking().FirstOrDefaultAsync(g => g.Key == key, ct);

    public async Task<IReadOnlyCollection<PersistedGrant>> GetAllAsync(PersistedGrantFilter filter, CancellationToken ct) =>
        await Filter(filter).AsNoTracking().ToListAsync(ct);

    public Task RemoveAsync(string key, CancellationToken ct) =>
        context.PersistedGrants.Where(g => g.Key == key).ExecuteDeleteAsync(ct);

    public Task RemoveAllAsync(PersistedGrantFilter filter, CancellationToken ct) =>
        Filter(filter).ExecuteDeleteAsync(ct);

    private IQueryable<PersistedGrant> Filter(PersistedGrantFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var clientIds = Combine(filter.ClientId, filter.ClientIds);
        if (string.IsNullOrWhiteSpace(filter.SubjectId) && string.IsNullOrWhiteSpace(filter.SessionId) && clientIds.Count == 0)
        {
            // An empty filter would match, and RemoveAllAsync would delete, every grant.
            throw new ArgumentException("A grant filter needs a subject, session or client.", nameof(filter));
        }

        var query = context.PersistedGrants.AsQueryable();
        if (!string.IsNullOrWhiteSpace(filter.SubjectId))
        {
            query = query.Where(g => g.SubjectId == filter.SubjectId);
        }

        if (!string.IsNullOrWhiteSpace(filter.SessionId))
        {
            query = query.Where(g => g.SessionId == filter.SessionId);
        }

        if (clientIds.Count > 0)
        {
            query = query.Where(g => clientIds.Contains(g.ClientId));
        }

        var types = Combine(filter.Type, filter.Types);
        if (types.Count > 0)
        {
            query = query.Where(g => types.Contains(g.Type));
        }

        return query;
    }

    private static List<string> Combine(string? single, IEnumerable<string>? many)
    {
        var values = many?.Where(v => !string.IsNullOrWhiteSpace(v)).ToList() ?? [];
        if (!string.IsNullOrWhiteSpace(single))
        {
            values.Add(single);
        }

        return values;
    }

    private static PersistedGrant Copy(PersistedGrant grant) => new()
    {
        Key = grant.Key,
        Type = grant.Type,
        SubjectId = grant.SubjectId,
        SessionId = grant.SessionId,
        ClientId = grant.ClientId,
        Description = grant.Description,
        CreationTime = grant.CreationTime,
        Expiration = grant.Expiration,
        ConsumedTime = grant.ConsumedTime,
        Data = grant.Data,
    };
}
