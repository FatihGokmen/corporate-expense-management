using System.Security.Claims;
using BuildingBlocks.Web;
using Duende.IdentityModel;
using Duende.IdentityServer.Models;
using Duende.IdentityServer.Validation;
using Identity.Application.Authentication;

namespace Identity.Api.IdentityServer;

/// <summary>Password grant with an extra <c>tenant</c> parameter, because the same email can exist in several tenants.</summary>
internal sealed class TenantPasswordValidator(ICredentialService credentials) : IResourceOwnerPasswordValidator
{
    public async Task ValidateAsync(ResourceOwnerPasswordValidationContext context, CancellationToken ct)
    {
        var tenantCode = context.Request.Raw[IdentityServerConfig.TenantParameter];
        var user = string.IsNullOrWhiteSpace(tenantCode)
            ? null
            : await credentials.ValidateAsync(tenantCode, context.UserName, context.Password, ct);

        context.Result = user is null
            ? new GrantValidationResult(TokenRequestErrors.InvalidGrant, "Invalid credentials")
            : new GrantValidationResult(
                user.UserId.ToString(),
                OidcConstants.AuthenticationMethods.Password,
                [new Claim(PlatformClaims.TenantId, user.TenantId.ToString())]);
    }
}
