using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Domain;
using Identity.Application.Abstractions;
using Identity.Domain.Tenants;
using Identity.Domain.Users;

namespace Identity.Application.Authentication;

public sealed class CredentialService(
    ITenantRepository tenants,
    IUserRepository users,
    ITenantContextSetter tenantContext,
    IPasswordHasher passwordHasher,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : ICredentialService
{
    // Checked when the user does not exist, so that response times do not reveal which emails are registered.
    private static string? _dummyHash;

    public async Task<AuthenticatedUser?> ValidateAsync(string tenantCode, string email, string password, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(tenantCode) || string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        var tenant = await FindTenantAsync(tenantCode, cancellationToken);
        if (tenant is not { IsActive: true })
        {
            passwordHasher.Verify(DummyHash, password);
            return null;
        }

        tenantContext.SetTenant(tenant.Id);
        var user = await users.GetByEmailAsync(User.NormalizeEmail(email), cancellationToken);
        if (user is null)
        {
            passwordHasher.Verify(DummyHash, password);
            return null;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (user.IsLockedOut(now))
        {
            return null;
        }

        if (!passwordHasher.Verify(user.PasswordHash, password))
        {
            user.RegisterFailedLogin(now);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return null;
        }

        if (user.AccessFailedCount > 0 || user.LockoutEndUtc is not null)
        {
            user.RegisterSuccessfulLogin();
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ToAuthenticatedUser(user);
    }

    public async Task<AuthenticatedUser?> FindActiveAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
    {
        var tenant = await tenants.GetByIdAsync(tenantId, cancellationToken);
        if (tenant is not { IsActive: true })
        {
            return null;
        }

        tenantContext.SetTenant(tenantId);
        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null || user.IsLockedOut(timeProvider.GetUtcNow().UtcDateTime))
        {
            return null;
        }

        return ToAuthenticatedUser(user);
    }

    private string DummyHash => _dummyHash ??= passwordHasher.Hash(Guid.NewGuid().ToString());

    private async Task<Tenant?> FindTenantAsync(string tenantCode, CancellationToken cancellationToken)
    {
        try
        {
            return await tenants.GetByCodeAsync(Tenant.NormalizeCode(tenantCode), cancellationToken);
        }
        catch (DomainException)
        {
            return null;
        }
    }

    private static AuthenticatedUser ToAuthenticatedUser(User user) =>
        new(user.Id, user.TenantId, user.Email, user.FullName, user.RoleNames);
}
