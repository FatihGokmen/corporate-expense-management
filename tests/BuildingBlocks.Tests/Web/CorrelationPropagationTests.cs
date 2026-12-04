using System.Net;
using BuildingBlocks.Web;
using BuildingBlocks.Web.Correlation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Tests.Web;

public class CorrelationPropagationTests
{
    private sealed class CapturingHandler : HttpMessageHandler
    {
        public string? ReceivedCorrelationId { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            ReceivedCorrelationId = request.Headers.TryGetValues(PlatformHeaders.CorrelationId, out var values)
                ? values.Single()
                : null;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    [Fact]
    public async Task Correlation_id_is_forwarded_by_http_client_factory_clients()
    {
        var downstream = new CapturingHandler();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddPlatformRequestContext();
        builder.Services.AddPlatformErrorHandling();
        builder.Services.AddHttpClient("downstream", c => c.BaseAddress = new Uri("http://downstream"))
            .AddHttpMessageHandler<CorrelationIdDelegatingHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => downstream);

        await using var app = builder.Build();
        app.UsePlatformMiddleware();
        app.MapGet("/forward", async (IHttpClientFactory factory) =>
        {
            await factory.CreateClient("downstream").GetAsync(new Uri("/x", UriKind.Relative));
            return Results.Ok();
        });
        await app.StartAsync();

        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/forward");
        request.Headers.Add(PlatformHeaders.CorrelationId, "flow-42");
        await client.SendAsync(request);

        Assert.Equal("flow-42", downstream.ReceivedCorrelationId);
    }
}
