using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingBlocks.Web.Authentication;
using Identity.Api.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Builder;
using Testcontainers.PostgreSql;

namespace Identity.IntegrationTests;

public sealed class PostgresContainer : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}

public class IdentityApiFactory(PostgresContainer postgres, int authPermitLimit = 1000, string? trustedProxy = null)
    : WebApplicationFactory<Program>
{
    public const string NotificationSecret = "test_notification_secret_value";

    public const string TokenEncryptionKey = "p6ysfjPLeUfN0FPoalgkDpVpp2j4ERdIxS3Zz3Z5iyTM3LwLkPNPliVeaqOu0TJUYxct/BXGGzUjxp0c+5FrqA==";

    /// <summary>The key the APIs share with the identity server; lets tests look inside an access token.</summary>
    public static AccessTokenEncryption Encryption { get; } =
        new(new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(Convert.FromBase64String(TokenEncryptionKey)));

    // Requests from the test client get this address, so the rate limiter treats them as external.
    public static readonly IPAddress ClientAddress = IPAddress.Parse("203.0.113.10");

    private readonly string _keyPath = Path.Combine(Path.GetTempPath(), "identity-tests-keys", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:IdentityDb", postgres.ConnectionString);
        builder.UseSetting("IdentityServer:IssuerUri", "http://identity");
        builder.UseSetting("IdentityServer:InternalBaseAddress", "http://localhost/");
        builder.UseSetting("IdentityServer:KeyPath", _keyPath);
        builder.UseSetting("IdentityServer:NotificationClientSecret", NotificationSecret);
        builder.UseSetting("TokenEncryption:Key", TokenEncryptionKey);
        builder.UseSetting("RateLimiting:Auth:PermitLimit", authPermitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Database:Seed", "true");
        if (trustedProxy is not null)
        {
            builder.UseSetting("ForwardedHeaders:KnownProxies:0", trustedProxy);
        }

        builder.UseSetting("Seq:ServerUrl", "");

        builder.ConfigureTestServices(services =>
        {
            services.AddHttpClient<TokenEndpointClient>()
                .ConfigurePrimaryHttpMessageHandler(() => Server.CreateHandler());
            services.AddTransient<IStartupFilter, ExternalClientAddressFilter>();
        });
    }

    /// <summary>Test-only header: the connection address the request should appear to come from.</summary>
    public const string RemoteAddressHeader = "X-Test-Remote-Ip";

    public HttpClient CreateExternalClient() => CreateDefaultClient(new ExternalClientMarker());

    public async Task<JsonElement> LoginAsync(string tenant, string email, string password = "Demo123!")
    {
        var response = await CreateExternalClient().PostAsJsonAsync("/api/v1/auth/login", new { tenantCode = tenant, email, password });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private sealed class ExternalClientMarker : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.Headers.Add("X-Test-External", "1");
            return base.SendAsync(request, cancellationToken);
        }
    }

    private sealed class ExternalClientAddressFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((HttpContext context, Func<Task> nextMiddleware) =>
            {
                if (context.Request.Headers.ContainsKey("X-Test-External"))
                {
                    context.Connection.RemoteIpAddress =
                        IPAddress.TryParse(context.Request.Headers[RemoteAddressHeader], out var address) ? address : ClientAddress;
                }

                return nextMiddleware();
            });
            next(app);
        };
    }
}
