using BuildingBlocks.Application.Abstractions;
using Identity.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Identity.Infrastructure.Persistence;

/// <summary>
/// PostgreSQL transaction-level advisory lock keyed by tenant. It is released automatically on commit or
/// rollback, so a crashed request cannot leave a tenant locked.
/// </summary>
internal sealed class TenantAdminLock(IdentityDbContext context, ITenantContext tenantContext) : ITenantAdminLock
{
    // First key of the two-part advisory lock: keeps these locks apart from any other use of advisory locks.
    private const int LockNamespace = 0x1D_0001;

    public async Task<ILockedTransaction> AcquireAsync(CancellationToken cancellationToken)
    {
        var key = KeyOf(tenantContext.RequiredTenantId);
        var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockNamespace}, {key})", cancellationToken);
            return new LockedTransaction(transaction);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    // Two tenants sharing a key would only wait for each other, never break the rule.
    private static int KeyOf(Guid tenantId)
    {
        var bytes = tenantId.ToByteArray();
        return BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ BitConverter.ToInt32(bytes, 8) ^ BitConverter.ToInt32(bytes, 12);
    }

    private sealed class LockedTransaction(IDbContextTransaction transaction) : ILockedTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken) => transaction.CommitAsync(cancellationToken);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
