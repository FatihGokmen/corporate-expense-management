using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Identity.Infrastructure.Persistence.Seed;

namespace Identity.IntegrationTests;

public class UsersApiTests(TokenTestsFixture fixture) : IClassFixture<TokenTestsFixture>
{
    private static readonly string[] PersonnelRole = ["Personnel"];
    private static readonly string[] HrRole = ["HR"];
    private static readonly string[] UnknownRole = ["Boss"];

    private IdentityApiFactory Factory => fixture.Factory;

    private async Task<HttpClient> ClientFor(string tenant, string email, string password = "Demo123!")
    {
        var tokens = await Factory.LoginAsync(tenant, email, password);
        var client = Factory.CreateExternalClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", tokens.GetProperty("accessToken").GetString());
        return client;
    }

    private static string UniqueEmail() => $"user-{Guid.NewGuid():N}@demo.com";

    private static async Task<string?> ErrorCode(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("code", out var code) ? code.GetString() : null;

    private static async Task<Guid> CreateUser(HttpClient admin, string email, params string[] roles)
    {
        var response = await admin.PostAsJsonAsync("/api/v1/users", new { email, fullName = "Test User", password = "Strong123", roles });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Admin_lists_only_users_of_own_tenant_without_password_hashes()
    {
        var admin = await ClientFor("acme", "admin@demo.com");

        var response = await admin.GetAsync("/api/v1/users?pageSize=100");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("password", body, StringComparison.OrdinalIgnoreCase);
        var ids = JsonDocument.Parse(body).RootElement.GetProperty("items").EnumerateArray().Select(u => u.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(SeedIds.AcmeAyse, ids);
        Assert.DoesNotContain(SeedIds.GlobexAyse, ids);
    }

    [Theory]
    [InlineData("hr@demo.com")]
    [InlineData("ayse@demo.com")]
    public async Task Non_admin_gets_403(string email)
    {
        var client = await ClientFor("acme", email);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"/api/v1/users/{SeedIds.AcmeMehmet}")).StatusCode);
    }

    [Fact]
    public async Task Anonymous_request_gets_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Factory.CreateExternalClient().GetAsync("/api/v1/users")).StatusCode);
    }

    [Fact]
    public async Task Every_signed_in_user_can_read_own_profile()
    {
        var client = await ClientFor("acme", "ayse@demo.com");

        var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/users/me");

        Assert.Equal(SeedIds.AcmeAyse, me.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Admin_of_acme_cannot_see_globex_user()
    {
        var admin = await ClientFor("acme", "admin@demo.com");

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/users/{SeedIds.GlobexAyse}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/v1/users/{SeedIds.GlobexAyse}")).StatusCode);
    }

    [Fact]
    public async Task Email_taken_in_same_tenant_is_409_but_free_in_another_tenant()
    {
        var acmeAdmin = await ClientFor("acme", "admin@demo.com");
        var globexAdmin = await ClientFor("globex", "admin@demo.com");
        var email = UniqueEmail();
        await CreateUser(acmeAdmin, email, "Personnel");

        var duplicate = await acmeAdmin.PostAsJsonAsync("/api/v1/users",
            new { email = email.ToUpperInvariant(), fullName = "Again", password = "Strong123", roles = PersonnelRole });

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("identity.email_taken", await ErrorCode(duplicate));
        await CreateUser(globexAdmin, email, "Personnel");
    }

    [Fact]
    public async Task Invalid_create_request_is_400()
    {
        var admin = await ClientFor("acme", "admin@demo.com");

        var response = await admin.PostAsJsonAsync("/api/v1/users",
            new { email = "not-an-email", fullName = "", password = "weak", roles = UnknownRole });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Created_user_can_login()
    {
        var admin = await ClientFor("acme", "admin@demo.com");
        var email = UniqueEmail();
        await CreateUser(admin, email, "HR");

        var tokens = await Factory.LoginAsync("acme", email, "Strong123");

        Assert.False(string.IsNullOrEmpty(tokens.GetProperty("accessToken").GetString()));
    }

    [Fact]
    public async Task Admin_cannot_delete_self_or_remove_own_admin_role()
    {
        var admin = await ClientFor("acme", "admin@demo.com");

        var delete = await admin.DeleteAsync($"/api/v1/users/{SeedIds.AcmeAdmin}");
        var demote = await admin.PutAsJsonAsync($"/api/v1/users/{SeedIds.AcmeAdmin}/roles", new { roles = HrRole });

        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
        Assert.Equal("identity.cannot_delete_self", await ErrorCode(delete));
        Assert.Equal(HttpStatusCode.Conflict, demote.StatusCode);
        Assert.Equal("identity.cannot_remove_own_admin", await ErrorCode(demote));
    }

    [Fact]
    public async Task Admin_whose_role_was_removed_cannot_use_old_token()
    {
        var demoted = await ClientFor("globex", "admin@demo.com");
        var manager = await ClientFor("globex", "yonetici@demo.com");

        var demote = await manager.PutAsJsonAsync($"/api/v1/users/{SeedIds.GlobexAdmin}/roles", new { roles = HrRole });
        Assert.Equal(HttpStatusCode.OK, demote.StatusCode);

        var attempt = await demoted.PutAsJsonAsync($"/api/v1/users/{SeedIds.GlobexManager}/roles", new { roles = HrRole });
        Assert.Equal(HttpStatusCode.Forbidden, attempt.StatusCode);
    }

    [Fact]
    public async Task Deleted_user_cannot_login()
    {
        var admin = await ClientFor("acme", "admin@demo.com");
        var email = UniqueEmail();
        var id = await CreateUser(admin, email, "Personnel");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/users/{id}")).StatusCode);

        var login = await Factory.CreateExternalClient().PostAsJsonAsync("/api/v1/auth/login",
            new { tenantCode = "acme", email, password = "Strong123" });
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/users/{id}")).StatusCode);
    }

    [Fact]
    public async Task Reset_password_invalidates_refresh_tokens_issued_before()
    {
        var admin = await ClientFor("acme", "admin@demo.com");
        var email = UniqueEmail();
        var id = await CreateUser(admin, email, "Personnel");
        var tokens = await Factory.LoginAsync("acme", email, "Strong123");

        await admin.PostAsJsonAsync($"/api/v1/users/{id}/reset-password", new { newPassword = "Changed456" });

        var refresh = await Factory.CreateExternalClient().PostAsJsonAsync(
            "/api/v1/auth/refresh", new { refreshToken = tokens.GetProperty("refreshToken").GetString() });
        Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
    }

    [Fact]
    public async Task Role_change_invalidates_refresh_tokens_issued_before()
    {
        var admin = await ClientFor("acme", "admin@demo.com");
        var email = UniqueEmail();
        var id = await CreateUser(admin, email, "Personnel");
        var tokens = await Factory.LoginAsync("acme", email, "Strong123");

        await admin.PutAsJsonAsync($"/api/v1/users/{id}/roles", new { roles = HrRole });

        var refresh = await Factory.CreateExternalClient().PostAsJsonAsync(
            "/api/v1/auth/refresh", new { refreshToken = tokens.GetProperty("refreshToken").GetString() });
        Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
    }

    [Fact]
    public async Task Reset_password_lets_user_login_with_new_password_only()
    {
        var admin = await ClientFor("acme", "admin@demo.com");
        var email = UniqueEmail();
        var id = await CreateUser(admin, email, "Personnel");

        var reset = await admin.PostAsJsonAsync($"/api/v1/users/{id}/reset-password", new { newPassword = "Changed456" });

        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        await Factory.LoginAsync("acme", email, "Changed456");
        var old = await Factory.CreateExternalClient().PostAsJsonAsync("/api/v1/auth/login",
            new { tenantCode = "acme", email, password = "Strong123" });
        Assert.Equal(HttpStatusCode.BadRequest, old.StatusCode);
    }

    [Fact]
    public async Task Locked_user_can_login_after_admin_unlocks()
    {
        var admin = await ClientFor("acme", "admin@demo.com");
        var email = UniqueEmail();
        var id = await CreateUser(admin, email, "Personnel");
        for (var i = 0; i < 5; i++)
        {
            await Factory.CreateExternalClient().PostAsJsonAsync("/api/v1/auth/login",
                new { tenantCode = "acme", email, password = "Wrong123" });
        }

        var locked = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/users/{id}");
        Assert.True(locked.GetProperty("isLockedOut").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/v1/users/{id}/unlock", null)).StatusCode);
        await Factory.LoginAsync("acme", email, "Strong123");
    }

    [Fact]
    public async Task Update_changes_name_and_email()
    {
        var admin = await ClientFor("acme", "admin@demo.com");
        var id = await CreateUser(admin, UniqueEmail(), "Personnel");
        var newEmail = UniqueEmail();

        var response = await admin.PutAsJsonAsync($"/api/v1/users/{id}", new { email = newEmail, fullName = "Renamed User" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Renamed User", user.GetProperty("fullName").GetString());
        Assert.Equal(newEmail, user.GetProperty("email").GetString());
    }
}

public class ControllerAuthorizationTests
{
    [Fact]
    public void Every_controller_action_declares_its_authorization()
    {
        var actions = typeof(Identity.Api.Controllers.UsersController).Assembly.GetTypes()
            .Where(t => typeof(Microsoft.AspNetCore.Mvc.ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly)
                .Select(m => (Controller: t, Method: m)))
            .ToList();

        var unprotected = actions
            .Where(a => a.Controller.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.IAuthorizeData), true).Length == 0
                && a.Controller.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.IAllowAnonymous), true).Length == 0
                && a.Method.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.IAuthorizeData), true).Length == 0
                && a.Method.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.IAllowAnonymous), true).Length == 0)
            .Select(a => $"{a.Controller.Name}.{a.Method.Name}")
            .ToList();

        Assert.NotEmpty(actions);
        Assert.Empty(unprotected);
    }
}
