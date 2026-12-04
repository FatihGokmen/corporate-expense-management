using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Yarp.ReverseProxy.Forwarder;

namespace Gateway.Tests;

/// <summary>Stands in for the backend services: records every forwarded request.</summary>
public sealed class FakeBackends : HttpMessageHandler
{
    public ConcurrentQueue<HttpRequestMessage> Requests { get; } = new();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);

        var body = request.RequestUri!.AbsolutePath.EndsWith("/openapi/v1.json", StringComparison.Ordinal)
            ? """{"openapi":"3.1.1","servers":[{"url":"http://expense:8080"}],"paths":{}}"""
            : "{}";
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        });
    }
}

public sealed class GatewayFactory : WebApplicationFactory<Program>
{
    public FakeBackends Backends { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ReverseProxy:Clusters:identity:Destinations:primary:Address", "http://identity.test/");
        builder.UseSetting("ReverseProxy:Clusters:expense:Destinations:primary:Address", "http://expense.test/");
        builder.UseSetting("Seq:ServerUrl", string.Empty);
        builder.ConfigureServices(services =>
            services.AddSingleton<IForwarderHttpClientFactory>(new FakeForwarderClientFactory(Backends)));
    }

    private sealed class FakeForwarderClientFactory(HttpMessageHandler handler) : IForwarderHttpClientFactory
    {
        public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) => new(handler, disposeHandler: false);
    }
}

public class GatewayTests : IClassFixture<GatewayFactory>
{
    private readonly GatewayFactory _factory;
    private readonly HttpClient _client;

    public GatewayTests(GatewayFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        while (_factory.Backends.Requests.TryDequeue(out _))
        {
        }
    }

    private HttpRequestMessage LastForwarded() => Assert.Single(_factory.Backends.Requests);

    [Fact]
    public async Task Expense_prefix_is_removed_before_forwarding()
    {
        var response = await _client.GetAsync(new Uri("/expense/api/v1/expenses?page=2", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("http://expense.test/api/v1/expenses?page=2", LastForwarded().RequestUri!.ToString());
    }

    [Fact]
    public async Task Identity_prefix_is_removed_before_forwarding()
    {
        await _client.GetAsync(new Uri("/identity/api/v1/users", UriKind.Relative));

        Assert.Equal("http://identity.test/api/v1/users", LastForwarded().RequestUri!.ToString());
    }

    [Fact]
    public async Task Token_endpoint_goes_to_identity_unchanged()
    {
        using var form = new FormUrlEncodedContent([new("grant_type", "password")]);

        await _client.PostAsync(new Uri("/connect/token", UriKind.Relative), form);

        var forwarded = LastForwarded();
        Assert.Equal(HttpMethod.Post, forwarded.Method);
        Assert.Equal("http://identity.test/connect/token", forwarded.RequestUri!.ToString());
    }

    [Theory]
    [InlineData("/expense/internal/v1/expenses/1")]
    [InlineData("/expense/Internal/v1/expenses/1")]
    [InlineData("/expense//internal/v1/expenses/1")]
    [InlineData("/expense/%69nternal/v1/expenses/1")]
    [InlineData("/identity/internal/anything")]
    public async Task Internal_endpoints_are_never_forwarded(string path)
    {
        var response = await _client.GetAsync(new Uri(path, UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_factory.Backends.Requests);
    }

    [Fact]
    public async Task Correlation_id_is_generated_and_forwarded()
    {
        var response = await _client.GetAsync(new Uri("/expense/api/v1/expenses", UriKind.Relative));

        var returned = response.Headers.GetValues("X-Correlation-ID").Single();
        Assert.False(string.IsNullOrWhiteSpace(returned));
        Assert.Equal(returned, LastForwarded().Headers.GetValues("X-Correlation-ID").Single());
    }

    [Fact]
    public async Task Incoming_correlation_id_is_kept()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/expense/api/v1/expenses");
        request.Headers.Add("X-Correlation-ID", "client-123");

        await _client.SendAsync(request);

        Assert.Equal("client-123", LastForwarded().Headers.GetValues("X-Correlation-ID").Single());
    }

    [Fact]
    public async Task Forwarded_headers_are_set_by_the_gateway()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/expense/api/v1/expenses");
        request.Headers.Add("X-Forwarded-For", "6.6.6.6");

        await _client.SendAsync(request);

        var forwarded = LastForwarded();
        // The client's value is replaced (the test server has no remote address, so nothing is sent).
        Assert.False(forwarded.Headers.TryGetValues("X-Forwarded-For", out var forwardedFor) && forwardedFor.Contains("6.6.6.6"));
        Assert.Equal("/expense", forwarded.Headers.GetValues("X-Forwarded-Prefix").Single());
    }

    [Fact]
    public async Task OpenApi_document_servers_point_to_the_gateway_prefix()
    {
        var document = await _client.GetFromJsonAsync<JsonElement>(new Uri("/expense/openapi/v1.json", UriKind.Relative));

        var server = Assert.Single(document.GetProperty("servers").EnumerateArray());
        Assert.Equal("/expense", server.GetProperty("url").GetString());
    }

    [Fact]
    public async Task Scalar_lists_both_api_documents()
    {
        var response = await _client.GetAsync(new Uri("/scalar", UriKind.Relative));
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // Scalar resolves these against the page's base path, so they end up as /identity/... and /expense/...
        Assert.Contains("\"url\":\"identity/openapi/v1.json\"", html, StringComparison.Ordinal);
        Assert.Contains("\"url\":\"expense/openapi/v1.json\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gateway_health_is_live()
    {
        var response = await _client.GetAsync(new Uri("/health/live", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(_factory.Backends.Requests);
    }

    [Fact]
    public async Task Rate_limit_applies_to_api_calls_but_not_to_health_checks()
    {
        using var limited = _factory.WithWebHostBuilder(b => b.UseSetting("Gateway:RequestsPerMinutePerIp", "2"));
        using var client = limited.CreateClient();

        for (var i = 0; i < 5; i++)
        {
            var health = await client.GetAsync(new Uri("/health/live", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        }

        await client.GetAsync(new Uri("/expense/api/v1/expenses", UriKind.Relative));
        await client.GetAsync(new Uri("/expense/api/v1/expenses", UriKind.Relative));
        var third = await client.GetAsync(new Uri("/expense/api/v1/expenses", UriKind.Relative));

        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
    }
}
