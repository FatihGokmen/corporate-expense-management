using BuildingBlocks.Application.Paging;
using BuildingBlocks.Infrastructure.Persistence;
using Identity.Application.Abstractions;
using Identity.Application.Users;
using Identity.Domain;
using Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

internal sealed class UserRepository(IdentityDbContext context)
    : EfRepository<User, IdentityDbContext>(context), IUserRepository
{
    public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        Set.FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

    public Task<bool> EmailExistsAsync(string normalizedEmail, Guid? exceptUserId, CancellationToken cancellationToken) =>
        Set.AnyAsync(u => u.NormalizedEmail == normalizedEmail && u.Id != exceptUserId, cancellationToken);

    public Task<int> CountActiveAdminsAsync(CancellationToken cancellationToken) =>
        Set.CountAsync(u => u.Roles.Any(r => r.Role == IdentityRoles.Admin), cancellationToken);

    public async Task<PagedResult<User>> ListAsync(UserListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var page = new PageRequest(query.Page, query.PageSize).Normalize();
        var users = Set.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            users = users.Where(u => EF.Functions.ILike(u.Email, pattern) || EF.Functions.ILike(u.FullName, pattern));
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            users = users.Where(u => u.Roles.Any(r => r.Role == query.Role));
        }

        var total = await users.LongCountAsync(cancellationToken);
        var items = await users
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<User>(items, page.Page, page.PageSize, total);
    }
}
