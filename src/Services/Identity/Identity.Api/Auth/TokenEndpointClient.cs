using Duende.IdentityModel.Client;
using Identity.Api.IdentityServer;
using Microsoft.Extensions.Options;

namespace Identity.Api.Auth;

/// <summary>
/// Calls this service's own OAuth endpoints, so the login API issues exactly the same tokens
/// as a client that talks to <c>/connect/token</c> directly.
/// </summary>
public sealed class TokenEndpointClient(HttpClient httpClient, IOptions<IdentityServerSettings> settings)
{
    private static readonly string Scopes = string.Join(' ', "expense.api", "identity.api", "offline_access");

    private Uri TokenEndpoint => new(settings.Value.InternalBaseAddress, "connect/token");

    private Uri RevocationEndpoint => new(settings.Value.InternalBaseAddress, "connect/revocation");

    public Task<TokenResponse> PasswordAsync(string tenantCode, string email, string password, CancellationToken ct) =>
        httpClient.RequestPasswordTokenAsync(
            new PasswordTokenRequest
            {
                Address = TokenEndpoint.ToString(),
                ClientId = IdentityServerConfig.ApiClientId,
                UserName = email,
                Password = password,
                Scope = Scopes,
                Parameters = { { IdentityServerConfig.TenantParameter, tenantCode } },
            },
            ct);

    public Task<TokenResponse> RefreshAsync(string refreshToken, CancellationToken ct) =>
        httpClient.RequestRefreshTokenAsync(
            new RefreshTokenRequest
            {
                Address = TokenEndpoint.ToString(),
                ClientId = IdentityServerConfig.ApiClientId,
                RefreshToken = refreshToken,
            },
            ct);

    public Task<TokenRevocationResponse> RevokeAsync(string refreshToken, CancellationToken ct) =>
        httpClient.RevokeTokenAsync(
            new TokenRevocationRequest
            {
                Address = RevocationEndpoint.ToString(),
                ClientId = IdentityServerConfig.ApiClientId,
                Token = refreshToken,
                TokenTypeHint = "refresh_token",
            },
            ct);
}
