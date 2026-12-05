using BuildingBlocks.Web;
using BuildingBlocks.Web.Authentication;
using BuildingBlocks.Web.Correlation;
using BuildingBlocks.Web.Logging;
using BuildingBlocks.Web.OpenApi;
using Identity.Api.Auth;
using Identity.Api.Hosting;
using Identity.Api.IdentityServer;
using Identity.Application;
using Identity.Infrastructure;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.UsePlatformSerilog("identity-api");

var settings = builder.Configuration.GetSection(IdentityServerSettings.SectionName).Get<IdentityServerSettings>() ?? new();
builder.Services.AddOptions<IdentityServerSettings>()
    .BindConfiguration(IdentityServerSettings.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddPlatformRequestContext();
builder.Services.AddPlatformErrorHandling();
builder.Services.AddIdentityApplication();
builder.Services.AddIdentityInfrastructure(
    builder.Configuration.GetConnectionString("IdentityDb")
        ?? throw new InvalidOperationException("Connection string 'IdentityDb' is missing."));

var keyPath = Path.GetFullPath(settings.KeyPath);
builder.Services.AddDataProtection()
    .SetApplicationName("identity-api")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(keyPath, "data-protection")));

builder.Services
    .AddIdentityServer(options =>
    {
        options.IssuerUri = settings.IssuerUri;
        options.EmitStaticAudienceClaim = false;
        options.KeyManagement.KeyPath = Path.Combine(keyPath, "signing");

        // Only the token flows are used; every other endpoint stays closed.
        options.Endpoints.EnableAuthorizeEndpoint = false;
        options.Endpoints.EnableJwtRequestUri = false;
        options.Endpoints.EnableEndSessionEndpoint = false;
        options.Endpoints.EnableCheckSessionEndpoint = false;
        options.Endpoints.EnableDeviceAuthorizationEndpoint = false;
        options.Endpoints.EnableBackchannelAuthenticationEndpoint = false;
        options.Endpoints.EnablePushedAuthorizationEndpoint = false;
        options.Endpoints.EnableUserInfoEndpoint = false;
        options.Endpoints.EnableIntrospectionEndpoint = false;

        options.Events.RaiseErrorEvents = true;
        options.Events.RaiseFailureEvents = true;
        options.Events.RaiseSuccessEvents = true;
    })
    .AddInMemoryApiScopes(IdentityServerConfig.ApiScopes)
    .AddInMemoryApiResources(IdentityServerConfig.ApiResources)
    .AddInMemoryClients(IdentityServerConfig.Clients(settings))
    .AddResourceOwnerValidator<TenantPasswordValidator>()
    .AddProfileService<ProfileService>()
    .AddAccessTokenEncryption(builder.Configuration);

// The users API lives in this host, so its tokens are validated in-process instead of over HTTP.
builder.Services.AddAuthentication()
    .AddLocalApi(options => options.ExpectedScope = PlatformScopes.IdentityApi);
builder.Services.AddPlatformAuthorization();

// IdentityServer serves /connect/* from middleware and its default scheme is a cookie, so a fallback policy would
// turn every unknown path into a login redirect. Here each controller declares its own authorization instead
// (enforced by a test).
builder.Services.Configure<AuthorizationOptions>(options => options.FallbackPolicy = null);

builder.Services.AddTransient<InternalCallMarkerHandler>();
builder.Services.AddHttpClient<TokenEndpointClient>()
    .AddHttpMessageHandler<CorrelationIdDelegatingHandler>()
    .AddHttpMessageHandler<InternalCallMarkerHandler>();
builder.Services.AddHostedService<ExpiredGrantCleanupService>();
builder.Services.AddTrustedForwardedHeaders(builder.Configuration);
builder.Services.AddAuthRateLimiting(builder.Configuration);

builder.Services.AddControllers();
builder.Services.AddPlatformOpenApi(
    "Identity API",
    "Sign-in, token and user administration endpoints. Sign in with POST /api/v1/auth/login using a tenant code "
    + "(acme or globex) and a demo user, then send the access token as a Bearer token.");
builder.Services.AddPlatformHealthChecks()
    .AddDbContextCheck<IdentityDbContext>(tags: [WebApplicationExtensions.ReadyTag]);

var app = builder.Build();

await app.InitializeDatabaseAsync();

app.UseForwardedHeaders();
app.UsePlatformMiddleware();
app.UseRateLimiter();
app.UseIdentityServer();
app.UseAuthorization();

app.MapControllers();
app.MapPlatformApiReference("Identity API");
app.MapPlatformHealthChecks();

await app.RunAsync();

public partial class Program;
