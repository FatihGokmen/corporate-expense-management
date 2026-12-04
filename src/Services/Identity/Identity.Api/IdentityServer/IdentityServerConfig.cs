using BuildingBlocks.Web;
using Duende.IdentityModel;
using Duende.IdentityServer;
using Duende.IdentityServer.Models;

namespace Identity.Api.IdentityServer;

public static class IdentityServerConfig
{
    public const string ApiClientId = "api-client";
    public const string NotificationClientId = "notification-service";
    public const string TenantParameter = "tenant";

    private static readonly string[] UserClaims =
    [
        PlatformClaims.TenantId,
        JwtClaimTypes.Name,
        JwtClaimTypes.Email,
        JwtClaimTypes.Role,
    ];

    public static IEnumerable<ApiScope> ApiScopes =>
    [
        new(PlatformScopes.ExpenseApi, "Expense API"),
        new(PlatformScopes.ExpenseInternal, "Expense API, service to service"),
        new(PlatformScopes.IdentityApi, "Identity API"),
    ];

    public static IEnumerable<ApiResource> ApiResources =>
    [
        new("expense-api", "Expense API", UserClaims)
        {
            Scopes = { PlatformScopes.ExpenseApi, PlatformScopes.ExpenseInternal },
        },
        new("identity-api", "Identity API", UserClaims)
        {
            Scopes = { PlatformScopes.IdentityApi },
        },
    ];

    public static IEnumerable<Client> Clients(IdentityServerSettings settings) =>
    [
        new()
        {
            // There is no user interface; API clients exchange tenant + email + password for tokens.
            ClientId = ApiClientId,
            ClientName = "API client",
            RequireClientSecret = false,
            AllowedGrantTypes = GrantTypes.ResourceOwnerPassword,
            AllowedScopes = { PlatformScopes.ExpenseApi, PlatformScopes.IdentityApi, IdentityServerConstants.StandardScopes.OfflineAccess },
            AllowOfflineAccess = true,
            AccessTokenLifetime = settings.AccessTokenLifetimeSeconds,
            RefreshTokenUsage = TokenUsage.OneTimeOnly,
            RefreshTokenExpiration = TokenExpiration.Sliding,
            SlidingRefreshTokenLifetime = (int)TimeSpan.FromHours(8).TotalSeconds,
            AbsoluteRefreshTokenLifetime = (int)TimeSpan.FromDays(7).TotalSeconds,
            // Role changes and deleted users take effect at the next refresh.
            UpdateAccessTokenClaimsOnRefresh = true,
        },
        new()
        {
            ClientId = NotificationClientId,
            ClientName = "Notification service",
            ClientSecrets = { new Secret(settings.NotificationClientSecret.Sha256()) },
            AllowedGrantTypes = GrantTypes.ClientCredentials,
            AllowedScopes = { PlatformScopes.ExpenseInternal },
            AccessTokenLifetime = 600,
        },
    ];
}
