using Identity.Application.Abstractions;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Security.Grants;

/// <summary>Removes the persisted grants (refresh tokens) of a user.</summary>
internal sealed class PersistedGrantSessionRevoker(IdentityDbContext context) : IUserSessionRevoker
{
    public Task RevokeAllAsync(Guid userId, CancellationToken cancellationToken)
    {
        var subject = userId.ToString();
        return context.PersistedGrants.Where(g => g.SubjectId == subject).ExecuteDeleteAsync(cancellationToken);
    }
}
