using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Security.Grants;

public sealed class ExpiredGrantCleaner(IdentityDbContext context, TimeProvider timeProvider)
{
    public Task<int> RemoveExpiredAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return context.PersistedGrants
            .Where(g => g.Expiration != null && g.Expiration < now)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
