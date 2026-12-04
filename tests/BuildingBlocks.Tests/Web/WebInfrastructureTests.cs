using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using BuildingBlocks.Application.Exceptions;
using BuildingBlocks.Domain;
using BuildingBlocks.Web;
using BuildingBlocks.Web.Tenancy;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;

namespace BuildingBlocks.Tests.Web;

public class WebInfrastructureTests : IAsyncLifetime
{
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddPlatformErrorHandling();

        _app = builder.Build();
        _app.UsePlatformMiddleware();

        _app.MapGet("/domain-error", () => { throw new DomainException("expense.self_approval", "Not allowed."); });
        _app.MapGet("/not-found", () => { throw new NotFoundException("Expense", Guid.NewGuid()); });
        _app.MapGet("/forbidden", () => { throw new ForbiddenException("No."); });
        _app.MapGet("/conflict", () => { throw new ConcurrencyConflictException(); });
        _app.MapGet("/boom", () => { throw new InvalidOperationException("secret connection string"); });
        _app.MapGet("/validation", () =>
        {
            throw new ValidationException([new ValidationFailure("Description", "Too short.")]);
        });
        _app.MapGet("/ok", () => Results.Ok());

        await _app.StartAsync();
        _client = _app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    private static async Task<JsonElement> ProblemOf(HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task DomainException_maps_to_409_with_code()
    {
        var response = await _client.GetAsync("/domain-error");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await ProblemOf(response);
        Assert.Equal("expense.self_approval", problem.GetProperty("code").GetString());
        Assert.Equal("Not allowed.", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task ValidationException_maps_to_400_with_errors()
    {
        var response = await _client.GetAsync("/validation");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await ProblemOf(response);
        Assert.Equal("Too short.", problem.GetProperty("errors").GetProperty("Description")[0].GetString());
    }

    [Fact]
    public async Task NotFound_forbidden_and_concurrency_map_to_404_403_409()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/not-found")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/forbidden")).StatusCode);

        var conflict = await _client.GetAsync("/conflict");
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal("concurrency_conflict", (await ProblemOf(conflict)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Unknown_exception_maps_to_500_without_details()
    {
        var response = await _client.GetAsync("/boom");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret connection string", body, StringComparison.Ordinal);
        Assert.True((await ProblemOf(response)).TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task Missing_correlation_header_is_generated_and_returned()
    {
        var response = await _client.GetAsync("/ok");

        Assert.True(response.Headers.TryGetValues(PlatformHeaders.CorrelationId, out var values));
        Assert.False(string.IsNullOrWhiteSpace(values.Single()));
    }

    [Fact]
    public async Task Incoming_correlation_header_is_preserved_and_added_to_problem()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/domain-error");
        request.Headers.Add(PlatformHeaders.CorrelationId, "abc-123");

        var response = await _client.SendAsync(request);

        Assert.Equal("abc-123", response.Headers.GetValues(PlatformHeaders.CorrelationId).Single());
        Assert.Equal("abc-123", (await ProblemOf(response)).GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Security_headers_are_added()
    {
        var response = await _client.GetAsync("/ok");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }

    private static RequestTenantContext TenantContextFor(ClaimsPrincipal user, string? tenantHeader)
    {
        var http = new DefaultHttpContext { User = user };
        if (tenantHeader is not null)
        {
            http.Request.Headers[PlatformHeaders.TenantId] = tenantHeader;
        }

        return new RequestTenantContext(new HttpContextAccessor { HttpContext = http });
    }

    private static ClaimsPrincipal UserToken(Guid tenantId) => new(new ClaimsIdentity(
        [
            new Claim(PlatformClaims.Subject, Guid.NewGuid().ToString()),
            new Claim(PlatformClaims.TenantId, tenantId.ToString()),
        ],
        "test"));

    private static ClaimsPrincipal ServiceToken() => new(new ClaimsIdentity(
        [new Claim(PlatformClaims.Scope, PlatformScopes.ExpenseInternal)],
        "test"));

    [Fact]
    public void Tenant_comes_from_user_token()
    {
        var tenant = Guid.NewGuid();

        var context = TenantContextFor(UserToken(tenant), tenantHeader: null);

        Assert.Equal(tenant, context.TenantId);
    }

    [Fact]
    public void Tenant_header_is_ignored_for_user_tokens()
    {
        var ownTenant = Guid.NewGuid();

        var context = TenantContextFor(UserToken(ownTenant), tenantHeader: Guid.NewGuid().ToString());

        Assert.Equal(ownTenant, context.TenantId);
    }

    [Fact]
    public void Tenant_header_is_used_for_internal_service_tokens()
    {
        var tenant = Guid.NewGuid();

        var context = TenantContextFor(ServiceToken(), tenantHeader: tenant.ToString());

        Assert.Equal(tenant, context.TenantId);
    }

    [Fact]
    public void Anonymous_request_has_no_tenant_even_with_header()
    {
        var context = TenantContextFor(new ClaimsPrincipal(new ClaimsIdentity()), tenantHeader: Guid.NewGuid().ToString());

        Assert.Null(context.TenantId);
        Assert.Throws<InvalidOperationException>(() => context.RequiredTenantId);
    }

    [Fact]
    public void Explicitly_set_tenant_wins()
    {
        var tenant = Guid.NewGuid();
        var context = new RequestTenantContext(new HttpContextAccessor());

        context.SetTenant(tenant);

        Assert.Equal(tenant, context.TenantId);
    }
}
