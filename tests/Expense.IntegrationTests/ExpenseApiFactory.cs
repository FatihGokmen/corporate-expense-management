using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BuildingBlocks.Application.Messaging;
using Expense.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;

namespace Expense.IntegrationTests;

[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<ExpenseApiFactory>
{
    public const string Name = "Expense API";
}

public sealed class ExpenseApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public RecordingPublisher Publisher { get; } = new();

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public async Task InitializeAsync() => await _postgres.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:ExpenseDb", _postgres.GetConnectionString());
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Auth:Authority", "http://identity.test");
        builder.UseSetting("TokenEncryption:Key", Convert.ToBase64String(new byte[64]));
        builder.UseSetting("Outbox:PollInterval", "00:00:00.200");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IMessagePublisher>();
            services.AddSingleton<IMessagePublisher>(Publisher);

            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                options.DefaultForbidScheme = TestAuthHandler.SchemeName;
            });
        });
    }

    public HttpClient ClientFor(Guid tenantId, Guid userId, params string[] roles)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.SubHeader, userId.ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.TenantHeader, tenantId.ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, string.Join(',', roles));
        client.DefaultRequestHeaders.Add(TestAuthHandler.ScopeHeader, "expense.api");
        return client;
    }

    public HttpClient ServiceClient(Guid? tenantHeader)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.ScopeHeader, "expense.internal");
        if (tenantHeader is not null)
        {
            client.DefaultRequestHeaders.Add("X-Tenant-Id", tenantHeader.ToString());
        }

        return client;
    }

    public HttpClient AcmeHr() => ClientFor(SeedIds.AcmeTenant, SeedIds.AcmeHr, "HR");

    public HttpClient AcmeAdmin() => ClientFor(SeedIds.AcmeTenant, SeedIds.AcmeAdmin, "Admin");

    public HttpClient AcmeManager() => ClientFor(SeedIds.AcmeTenant, SeedIds.AcmeManager, "HR", "Admin");

    public HttpClient AcmeAyse() => ClientFor(SeedIds.AcmeTenant, SeedIds.AcmeAyse, "Personnel");

    public HttpClient GlobexAyse() => ClientFor(SeedIds.GlobexTenant, SeedIds.GlobexAyse, "Personnel");

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var value = await response.Content.ReadFromJsonAsync<T>(Json);
        return value ?? throw new InvalidOperationException("Empty response body.");
    }
}
