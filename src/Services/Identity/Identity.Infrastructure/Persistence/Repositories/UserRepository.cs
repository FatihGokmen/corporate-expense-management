using BuildingBlocks.Domain;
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
    private const string LikeEscape = "\\";

    public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        Set.FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

    public Task ReloadAsync(User user, CancellationToken cancellationToken) =>
        Context.Entry(user).ReloadAsync(cancellationToken);

    public Task<bool> EmailExistsAsync(string normalizedEmail, Guid? exceptUserId, CancellationToken cancellationToken) =>
        Set.AnyAsync(u => u.NormalizedEmail == normalizedEmail && u.Id != exceptUserId, cancellationToken);

    public Task<int> CountActiveAdminsAsync(DateTime nowUtc, CancellationToken cancellationToken) =>
        Set.CountAsync(
            u => u.Roles.Any(r => r.Role == Roles.Admin) && (u.LockoutEndUtc == null || u.LockoutEndUtc <= nowUtc),
            cancellationToken);

    public async Task<PagedResult<User>> ListAsync(UserListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var page = new PageRequest(query.Page, query.PageSize).Normalize();
        var users = Set.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{EscapeLikePattern(query.Search.Trim())}%";
            users = users.Where(u =>
                EF.Functions.ILike(u.Email, pattern, LikeEscape) || EF.Functions.ILike(u.FullName, pattern, LikeEscape));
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

    /// <summary>User input is searched as plain text: LIKE wildcards are escaped.</summary>
    private static string EscapeLikePattern(string value) => value
        .Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
        .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
        .Replace("_", LikeEscape + "_", StringComparison.Ordinal);
}
