using BuildingBlocks.Web.Authentication;
using Duende.IdentityModel;
using Duende.IdentityServer.Configuration;
using Duende.IdentityServer.Models;
using Duende.IdentityServer.Services;

namespace Identity.Api.IdentityServer;

/// <summary>
/// Signs access tokens as usual, then encrypts them so their claims cannot be read by the client.
/// Identity tokens are not issued by this service's grants and are left unchanged.
/// </summary>
public sealed class EncryptedTokenCreationService(
    TimeProvider timeProvider,
    IKeyMaterialService keys,
    IdentityServerOptions options,
    ILogger<DefaultTokenCreationService> logger,
    AccessTokenEncryption encryption)
    : DefaultTokenCreationService(timeProvider, keys, options, logger)
{
    public override async Task<string> CreateTokenAsync(Token token, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(token);

        var signed = await base.CreateTokenAsync(token, ct);
        return token.Type == OidcConstants.TokenTypes.AccessToken
            ? encryption.Encrypt(signed)
            : signed;
    }
}
