using System.Net;
using System.Net.Http.Json;

namespace Identity.IntegrationTests;

public sealed class ForwardedHeadersTests : IAsyncLifetime
{
    private const string Gateway = "203.0.113.10";

    private readonly PostgresContainer _postgres = new();
    private IdentityApiFactory _factory = null!;

    public async Task InitializeAsync()
    {
        await _postgres.InitializeAsync();
        _factory = new IdentityApiFactory(_postgres, authPermitLimit: 2, trustedProxy: Gateway);
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    private async Task<HttpStatusCode> LoginFrom(string remoteAddress, string? forwardedFor = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { tenantCode = "acme", email = "hr@demo.com", password = "Wrong123!" }),
        };
        request.Headers.Add(IdentityApiFactory.RemoteAddressHeader, remoteAddress);
        if (forwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        }

        return (await _factory.CreateExternalClient().SendAsync(request)).StatusCode;
    }

    [Fact]
    public async Task Clients_behind_the_trusted_gateway_get_separate_buckets()
    {
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await LoginFrom(Gateway, "198.51.100.1"));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await LoginFrom(Gateway, "198.51.100.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginFrom(Gateway, "198.51.100.1"));

        Assert.NotEqual(HttpStatusCode.TooManyRequests, await LoginFrom(Gateway, "198.51.100.2"));
    }

    [Fact]
    public async Task Forwarded_for_from_an_untrusted_address_is_ignored()
    {
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await LoginFrom("192.0.2.50", "198.51.100.11"));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await LoginFrom("192.0.2.50", "198.51.100.12"));

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginFrom("192.0.2.50", "198.51.100.13"));
    }

    [Fact]
    public async Task Loopback_callers_are_limited_like_everyone_else()
    {
        await LoginFrom("127.0.0.1");
        await LoginFrom("127.0.0.1");

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginFrom("127.0.0.1"));
    }
}
