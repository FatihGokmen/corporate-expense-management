using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Exceptions;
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
    private const int MaxSaveAttempts = 3;

    // Checked whenever the real hash is not, so that response times do not reveal
    // which emails are registered or which accounts are locked.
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
            passwordHasher.Verify(DummyHash, password);
            return null;
        }

        if (!passwordHasher.Verify(user.PasswordHash, password))
        {
            await RegisterFailedLoginAsync(user, now, cancellationToken);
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

    private string DummyHash => LazyInitializer.EnsureInitialized(ref _dummyHash, () => passwordHasher.Hash(Guid.NewGuid().ToString()));

    /// <summary>
    /// Parallel failed attempts on the same account conflict on the row version; the losing attempt
    /// is applied again on the current state, so no failure is lost from the lockout counter.
    /// </summary>
    private async Task RegisterFailedLoginAsync(User user, DateTime now, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            user.RegisterFailedLogin(now);
            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (ConcurrencyConflictException) when (attempt < MaxSaveAttempts)
            {
                await users.ReloadAsync(user, cancellationToken);
            }
        }
    }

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
