using BuildingBlocks.Web.Authentication;
using Duende.IdentityModel;
using Duende.IdentityServer.Validation;
using Microsoft.IdentityModel.Tokens;
using TokenValidationResult = Duende.IdentityServer.Validation.TokenValidationResult;

namespace Identity.Api.IdentityServer;

/// <summary>
/// The users API in this host validates tokens through IdentityServer's own validator, which only knows signed
/// tokens. This decorator decrypts the access token first and hands the inner signed token to it, so signature,
/// lifetime, scope and revocation checks stay IdentityServer's. Unencrypted access tokens are refused.
/// </summary>
public sealed partial class DecryptingTokenValidator(
    ITokenValidator inner,
    AccessTokenEncryption encryption,
    ILogger<DecryptingTokenValidator> logger) : ITokenValidator
{
    public Task<TokenValidationResult> ValidateAccessTokenAsync(string token, string? expectedScope = null, CancellationToken ct = default)
    {
        if (!AccessTokenEncryption.IsEncrypted(token))
        {
            return Task.FromResult(Invalid());
        }

        string signed;
        try
        {
            signed = encryption.Decrypt(token);
        }
        catch (SecurityTokenException ex)
        {
            LogDecryptionFailed(logger, ex);
            return Task.FromResult(Invalid());
        }

        return inner.ValidateAccessTokenAsync(signed, expectedScope, ct);
    }

    public Task<TokenValidationResult> ValidateIdentityTokenAsync(string token, string? clientId = null, bool validateLifetime = true, CancellationToken ct = default) =>
        inner.ValidateIdentityTokenAsync(token, clientId, validateLifetime, ct);

    private static TokenValidationResult Invalid() => new()
    {
        IsError = true,
        Error = OidcConstants.ProtectedResourceErrors.InvalidToken,
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "Access token could not be decrypted")]
    private static partial void LogDecryptionFailed(ILogger logger, Exception exception);
}
