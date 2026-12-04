using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Paging;
using Identity.Application.Users;
using Identity.Domain.Users;

namespace Identity.Application.Abstractions;

public interface IUserRepository : IRepository<User>
{
    Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken cancellationToken);

    Task<bool> EmailExistsAsync(string normalizedEmail, Guid? exceptUserId, CancellationToken cancellationToken);

    Task<int> CountActiveAdminsAsync(CancellationToken cancellationToken);

    Task<PagedResult<User>> ListAsync(UserListQuery query, CancellationToken cancellationToken);
}
