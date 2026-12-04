using System.Security.Claims;

namespace BuildingBlocks.Web.Authentication;

public static class ClaimsPrincipalExtensions
{
    public static Guid? FindGuid(this ClaimsPrincipal principal, string claimType) =>
        Guid.TryParse(principal.FindFirst(claimType)?.Value, out var value) ? value : null;

    public static bool HasScope(this ClaimsPrincipal principal, string scope) =>
        principal.FindAll(PlatformClaims.Scope)
            .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(scope, StringComparer.Ordinal);

    /// <summary>A token issued to a service through client credentials: it has no user (sub) claim.</summary>
    public static bool IsInternalService(this ClaimsPrincipal principal) =>
        principal.Identity?.IsAuthenticated == true
        && principal.FindFirst(PlatformClaims.Subject) is null
        && principal.HasScope(PlatformScopes.ExpenseInternal);
}
