namespace Identity.Application.Authentication;

public interface ICredentialService
{
    /// <summary>
    /// Checks the credentials of a user in the given tenant. Returns null for every kind of failure
    /// (unknown tenant or user, locked account, wrong password) so callers cannot tell them apart.
    /// </summary>
    Task<AuthenticatedUser?> ValidateAsync(string tenantCode, string email, string password, CancellationToken cancellationToken);

    /// <summary>Returns the user if it can still receive tokens: exists, not locked out and its tenant is active.</summary>
    Task<AuthenticatedUser?> FindActiveAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken);
}
