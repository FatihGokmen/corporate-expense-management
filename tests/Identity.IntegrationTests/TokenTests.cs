using BuildingBlocks.Domain;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingBlocks.Application.Abstractions;
using Identity.Application.Abstractions;
using Identity.Domain;
using Identity.Domain.Users;
using Identity.Infrastructure.Persistence.Seed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Identity.IntegrationTests;

public sealed class TokenTestsFixture : IAsyncLifetime
{
    public PostgresContainer Postgres { get; } = new();

    public IdentityApiFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await Postgres.InitializeAsync();
        Factory = new IdentityApiFactory(Postgres);
        _ = Factory.Server;
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await Postgres.DisposeAsync();
    }
}

public class TokenTests(TokenTestsFixture fixture) : IClassFixture<TokenTestsFixture>
{
    private IdentityApiFactory Factory => fixture.Factory;

    private static JsonWebToken Read(JsonElement tokens) =>
        new(IdentityApiFactory.Encryption.Decrypt(tokens.GetProperty("accessToken").GetString()!));

    private async Task<HttpResponseMessage> LoginRaw(string tenant, string email, string password) =>
        await Factory.CreateExternalClient().PostAsJsonAsync("/api/v1/auth/login", new { tenantCode = tenant, email, password });

    private async Task<User> CreateUser(Guid tenantId, string email)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId);
        var user = User.Create(email, "Test User", sp.GetRequiredService<IPasswordHasher>().Hash("Demo123!"), [Roles.Personnel]);
        await sp.GetRequiredService<IUserRepository>().AddAsync(user, CancellationToken.None);
        await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
        return user;
    }

    private async Task DeleteUser(Guid tenantId, Guid userId)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId);
        var users = sp.GetRequiredService<IUserRepository>();
        users.Remove((await users.GetByIdAsync(userId, CancellationToken.None))!);
        await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Login_returns_access_and_refresh_token_with_tenant_and_role_claims()
    {
        var tokens = await Factory.LoginAsync("acme", "yonetici@demo.com");

        Assert.False(string.IsNullOrEmpty(tokens.GetProperty("refreshToken").GetString()));
        Assert.Equal(900, tokens.GetProperty("expiresIn").GetInt32());

        var jwt = Read(tokens);
        Assert.Equal("at+jwt", jwt.Typ);
        Assert.Equal("http://identity", jwt.Issuer);
        Assert.Equal(SeedIds.AcmeManager.ToString(), jwt.Subject);
        Assert.Equal(SeedIds.AcmeTenant.ToString(), jwt.GetClaim("tenant_id").Value);
        Assert.Equal("Zeynep Aydın", jwt.GetClaim("name").Value);
        var roles = jwt.Claims.Where(c => c.Type == "role").Select(c => c.Value).Order().ToList();
        Assert.Equal(["Admin", "HR"], roles);
        Assert.Contains("expense-api", jwt.Audiences);
        Assert.Contains("identity-api", jwt.Audiences);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_user_return_same_error()
    {
        var wrongPassword = await LoginRaw("acme", "hr@demo.com", "Wrong123!");
        var unknownUser = await LoginRaw("acme", "nobody@demo.com", "Wrong123!");
        var unknownTenant = await LoginRaw("initech", "hr@demo.com", "Demo123!");

        Assert.Equal(HttpStatusCode.BadRequest, wrongPassword.StatusCode);
        var expected = await wrongPassword.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("invalid_grant", expected.GetProperty("title").GetString());
        Assert.Equal("Invalid credentials", expected.GetProperty("detail").GetString());

        foreach (var response in new[] { unknownUser, unknownTenant })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(expected.GetProperty("title").GetString(), body.GetProperty("title").GetString());
            Assert.Equal(expected.GetProperty("detail").GetString(), body.GetProperty("detail").GetString());
        }
    }

    [Fact]
    public async Task Sixth_attempt_after_five_failures_is_rejected_even_with_correct_password()
    {
        await CreateUser(SeedIds.AcmeTenant, "lockout@demo.com");

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await LoginRaw("acme", "lockout@demo.com", "Wrong123!")).StatusCode);
        }

        var sixth = await LoginRaw("acme", "lockout@demo.com", "Demo123!");
        Assert.Equal(HttpStatusCode.BadRequest, sixth.StatusCode);
    }

    [Fact]
    public async Task Refresh_token_can_be_used_once()
    {
        var tokens = await Factory.LoginAsync("acme", "ayse@demo.com");
        var refreshToken = tokens.GetProperty("refreshToken").GetString();
        var client = Factory.CreateExternalClient();

        var first = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken });
        var second = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var refreshed = await first.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEqual(refreshToken, refreshed.GetProperty("refreshToken").GetString());
        Assert.Equal(SeedIds.AcmeAyse.ToString(), Read(refreshed).Subject);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    [Fact]
    public async Task Revoked_refresh_token_cannot_be_used()
    {
        var tokens = await Factory.LoginAsync("acme", "mehmet@demo.com");
        var refreshToken = tokens.GetProperty("refreshToken").GetString();
        var client = Factory.CreateExternalClient();

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken })).StatusCode);
    }

    [Fact]
    public async Task Client_credentials_token_has_internal_scope_and_no_sub()
    {
        var response = await Factory.CreateExternalClient().PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = "notification-service",
            ["client_secret"] = IdentityApiFactory.NotificationSecret,
            ["scope"] = "expense.internal",
        }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var jwt = new JsonWebToken(IdentityApiFactory.Encryption.Decrypt(body.GetProperty("access_token").GetString()!));
        Assert.Equal("expense.internal", jwt.GetClaim("scope").Value);
        Assert.False(jwt.TryGetClaim("sub", out _));
        Assert.False(jwt.TryGetClaim("tenant_id", out _));
        Assert.Equal(["expense-api"], jwt.Audiences);
    }

    [Fact]
    public async Task Client_credentials_with_wrong_secret_is_rejected()
    {
        var response = await Factory.CreateExternalClient().PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = "notification-service",
            ["client_secret"] = "wrong",
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Same_email_logs_into_correct_tenant()
    {
        var acme = Read(await Factory.LoginAsync("acme", "admin@demo.com"));
        var globex = Read(await Factory.LoginAsync("globex", "admin@demo.com"));

        Assert.Equal(SeedIds.AcmeTenant.ToString(), acme.GetClaim("tenant_id").Value);
        Assert.Equal(SeedIds.AcmeAdmin.ToString(), acme.Subject);
        Assert.Equal(SeedIds.GlobexTenant.ToString(), globex.GetClaim("tenant_id").Value);
        Assert.Equal(SeedIds.GlobexAdmin.ToString(), globex.Subject);
    }

    [Fact]
    public async Task Deleted_user_cannot_login_or_refresh()
    {
        var user = await CreateUser(SeedIds.GlobexTenant, "leaver@demo.com");
        var tokens = await Factory.LoginAsync("globex", "leaver@demo.com");

        await DeleteUser(SeedIds.GlobexTenant, user.Id);

        Assert.Equal(HttpStatusCode.BadRequest, (await LoginRaw("globex", "leaver@demo.com", "Demo123!")).StatusCode);
        var refresh = await Factory.CreateExternalClient().PostAsJsonAsync(
            "/api/v1/auth/refresh", new { refreshToken = tokens.GetProperty("refreshToken").GetString() });
        Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
    }

    [Fact]
    public async Task Unused_identity_server_endpoints_are_closed()
    {
        var client = Factory.CreateExternalClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/connect/authorize")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/connect/userinfo")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/.well-known/openid-configuration")).StatusCode);
    }
}

public sealed class RateLimitTests : IAsyncLifetime
{
    private readonly PostgresContainer _postgres = new();
    private IdentityApiFactory _factory = null!;

    public async Task InitializeAsync()
    {
        await _postgres.InitializeAsync();
        _factory = new IdentityApiFactory(_postgres, authPermitLimit: 3);
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task Login_is_limited_per_client_address()
    {
        var client = _factory.CreateExternalClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { tenantCode = "acme", email = "hr@demo.com", password = "Demo123!" });
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
    }
}
