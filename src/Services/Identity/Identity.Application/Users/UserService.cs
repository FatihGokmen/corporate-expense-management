using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Exceptions;
using BuildingBlocks.Application.Paging;
using BuildingBlocks.Domain;
using FluentValidation;
using Identity.Application.Abstractions;
using Identity.Domain;
using Identity.Domain.Users;

namespace Identity.Application.Users;

/// <summary>
/// Admin operations on users.
/// <list type="bullet">
/// <item>Tenant isolation comes from the persistence filters: a user of another tenant is simply not found.</item>
/// <item>Every write checks the caller's current roles in the database, so an Admin whose role was removed
/// cannot keep managing users with a token issued earlier.</item>
/// <item>Changes that can remove an Admin run under the tenant lock, so the last Admin rule holds under concurrency.</item>
/// <item>Password resets, role changes and deletions end the user's existing sessions.</item>
/// </list>
/// </summary>
public sealed class UserService(
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ITenantAdminLock adminLock,
    IUserSessionRevoker sessions,
    IPasswordHasher passwordHasher,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IValidator<CreateUserRequest> createValidator,
    IValidator<UpdateUserRequest> updateValidator,
    IValidator<SetRolesRequest> rolesValidator,
    IValidator<ResetPasswordRequest> passwordValidator,
    IValidator<UserListQuery> queryValidator) : IUserService
{
    public async Task<PagedResult<UserDto>> ListAsync(UserListQuery query, CancellationToken cancellationToken)
    {
        await queryValidator.ValidateAndThrowAsync(query, cancellationToken);
        var page = await users.ListAsync(query, cancellationToken);
        return page.Map(ToDto);
    }

    public async Task<UserDto> GetAsync(Guid id, CancellationToken cancellationToken) =>
        ToDto(await LoadAsync(id, cancellationToken));

    public async Task<UserDto> GetCurrentAsync(CancellationToken cancellationToken)
    {
        var id = currentUser.UserId ?? throw new ForbiddenException("The request has no signed-in user.");
        return ToDto(await LoadAsync(id, cancellationToken));
    }

    public async Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken)
    {
        await createValidator.ValidateAndThrowAsync(request, cancellationToken);
        await EnsureCallerIsAdminAsync(cancellationToken);
        await EnsureEmailIsFreeAsync(request.Email, null, cancellationToken);

        var user = User.Create(request.Email, request.FullName, passwordHasher.Hash(request.Password), request.Roles);
        await users.AddAsync(user, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToDto(user);
    }

    public async Task<UserDto> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken)
    {
        await updateValidator.ValidateAndThrowAsync(request, cancellationToken);
        await EnsureCallerIsAdminAsync(cancellationToken);
        var user = await LoadAsync(id, cancellationToken);
        await EnsureEmailIsFreeAsync(request.Email, user.Id, cancellationToken);

        user.UpdateProfile(request.Email, request.FullName);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToDto(user);
    }

    public async Task<UserDto> SetRolesAsync(Guid id, SetRolesRequest request, CancellationToken cancellationToken)
    {
        await rolesValidator.ValidateAndThrowAsync(request, cancellationToken);
        await using var transaction = await adminLock.AcquireAsync(cancellationToken);
        var caller = await EnsureCallerIsAdminAsync(cancellationToken);
        var user = await LoadAsync(id, cancellationToken);

        var losesAdmin = user.HasRole(IdentityRoles.Admin) && !request.Roles.Contains(IdentityRoles.Admin, StringComparer.Ordinal);
        if (losesAdmin && user.Id == caller.Id)
        {
            throw new DomainException(IdentityErrors.CannotRemoveOwnAdmin, "You cannot remove your own Admin role.");
        }

        if (losesAdmin)
        {
            await EnsureNotLastAdminAsync(cancellationToken);
        }

        user.SetRoles(request.Roles);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await sessions.RevokeAllAsync(user.Id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToDto(user);
    }

    public async Task ResetPasswordAsync(Guid id, ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        await passwordValidator.ValidateAndThrowAsync(request, cancellationToken);
        await EnsureCallerIsAdminAsync(cancellationToken);
        var user = await LoadAsync(id, cancellationToken);

        // Sessions first: if saving fails afterwards the user only has to sign in again.
        await sessions.RevokeAllAsync(user.Id, cancellationToken);
        user.ChangePassword(passwordHasher.Hash(request.NewPassword));
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task UnlockAsync(Guid id, CancellationToken cancellationToken)
    {
        await EnsureCallerIsAdminAsync(cancellationToken);
        var user = await LoadAsync(id, cancellationToken);

        user.Unlock();
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await adminLock.AcquireAsync(cancellationToken);
        var caller = await EnsureCallerIsAdminAsync(cancellationToken);
        var user = await LoadAsync(id, cancellationToken);

        if (user.Id == caller.Id)
        {
            throw new DomainException(IdentityErrors.CannotDeleteSelf, "You cannot delete your own account.");
        }

        if (user.HasRole(IdentityRoles.Admin))
        {
            await EnsureNotLastAdminAsync(cancellationToken);
        }

        users.Remove(user);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await sessions.RevokeAllAsync(user.Id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<User> LoadAsync(Guid id, CancellationToken cancellationToken) =>
        await users.GetByIdAsync(id, cancellationToken) ?? throw new NotFoundException("User", id);

    private async Task<User> EnsureCallerIsAdminAsync(CancellationToken cancellationToken)
    {
        var callerId = currentUser.UserId ?? throw new ForbiddenException("The request has no signed-in user.");
        var caller = await users.GetByIdAsync(callerId, cancellationToken);
        return caller is not null && caller.HasRole(IdentityRoles.Admin)
            ? caller
            : throw new ForbiddenException("Only administrators can manage users.");
    }

    private async Task EnsureEmailIsFreeAsync(string email, Guid? exceptUserId, CancellationToken cancellationToken)
    {
        if (await users.EmailExistsAsync(User.NormalizeEmail(email), exceptUserId, cancellationToken))
        {
            throw new DomainException(IdentityErrors.EmailTaken, "A user with this email already exists.");
        }
    }

    private async Task EnsureNotLastAdminAsync(CancellationToken cancellationToken)
    {
        if (await users.CountActiveAdminsAsync(timeProvider.GetUtcNow().UtcDateTime, cancellationToken) <= 1)
        {
            throw new DomainException(IdentityErrors.LastAdmin, "The tenant must keep at least one Admin.");
        }
    }

    private UserDto ToDto(User user) => new(
        user.Id,
        user.Email,
        user.FullName,
        user.RoleNames,
        user.IsLockedOut(timeProvider.GetUtcNow().UtcDateTime),
        user.CreatedAt);
}
