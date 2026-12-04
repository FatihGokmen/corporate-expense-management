using BuildingBlocks.Application.Paging;

namespace Identity.Application.Users;

/// <summary>User administration within the caller's tenant.</summary>
public interface IUserService
{
    Task<PagedResult<UserDto>> ListAsync(UserListQuery query, CancellationToken cancellationToken);

    Task<UserDto> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<UserDto> GetCurrentAsync(CancellationToken cancellationToken);

    Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken);

    Task<UserDto> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken);

    Task<UserDto> SetRolesAsync(Guid id, SetRolesRequest request, CancellationToken cancellationToken);

    Task ResetPasswordAsync(Guid id, ResetPasswordRequest request, CancellationToken cancellationToken);

    Task UnlockAsync(Guid id, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);
}
