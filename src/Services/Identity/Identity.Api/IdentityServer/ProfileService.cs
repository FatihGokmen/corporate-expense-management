using System.Security.Claims;
using BuildingBlocks.Web;
using Duende.IdentityModel;
using Duende.IdentityServer.Extensions;
using Duende.IdentityServer.Models;
using Duende.IdentityServer.Services;
using Identity.Application.Authentication;

namespace Identity.Api.IdentityServer;

/// <summary>Reads claims from the database on every token, so refreshed tokens carry current roles.</summary>
internal sealed class ProfileService(ICredentialService credentials) : IProfileService
{
    public async Task GetProfileDataAsync(ProfileDataRequestContext context, CancellationToken ct)
    {
        var user = await FindUserAsync(context.Subject, ct);
        if (user is null)
        {
            return;
        }

        List<Claim> claims =
        [
            new(PlatformClaims.TenantId, user.TenantId.ToString()),
            new(JwtClaimTypes.Name, user.FullName),
            new(JwtClaimTypes.Email, user.Email),
            .. user.Roles.Select(role => new Claim(JwtClaimTypes.Role, role)),
        ];

        context.AddRequestedClaims(claims);
    }

    public async Task IsActiveAsync(IsActiveContext context, CancellationToken ct) =>
        context.IsActive = await FindUserAsync(context.Subject, ct) is not null;

    private Task<AuthenticatedUser?> FindUserAsync(ClaimsPrincipal subject, CancellationToken ct)
    {
        if (!Guid.TryParse(subject.GetSubjectId(), out var userId)
            || !Guid.TryParse(subject.FindFirst(PlatformClaims.TenantId)?.Value, out var tenantId))
        {
            return Task.FromResult<AuthenticatedUser?>(null);
        }

        return credentials.FindActiveAsync(tenantId, userId, ct);
    }
}
