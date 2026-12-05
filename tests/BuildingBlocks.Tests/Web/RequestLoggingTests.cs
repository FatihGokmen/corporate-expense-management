using System.Collections.Concurrent;
using BuildingBlocks.Web;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace BuildingBlocks.Tests.Web;

public class RequestLoggingTests : IAsyncLifetime
{
    private readonly CollectingSink _sink = new();
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddPlatformErrorHandling();
        builder.Services.AddSerilog(logger => logger.MinimumLevel.Information().WriteTo.Sink(_sink));

        _app = builder.Build();
        _app.UsePlatformMiddleware();
        _app.MapGet("/validation", () =>
        {
            throw new ValidationException([new ValidationFailure("Description", "Too short.")]);
        });
        _app.MapGet("/boom", () => { throw new InvalidOperationException("Unexpected."); });

        await _app.StartAsync();
        _client = _app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    private LogEvent RequestLogFor(string path) =>
        Assert.Single(_sink.Events, e =>
            e.Properties.TryGetValue("RequestPath", out var value) && value.ToString() == $"\"{path}\"");

    [Fact]
    public async Task Request_mapped_to_400_is_logged_with_400()
    {
        await _client.GetAsync("/validation");

        var log = RequestLogFor("/validation");
        Assert.Equal("400", log.Properties["StatusCode"].ToString());
        Assert.Null(log.Exception);
    }

    [Fact]
    public async Task Unhandled_error_is_logged_with_500()
    {
        await _client.GetAsync("/boom");

        var log = RequestLogFor("/boom");
        Assert.Equal("500", log.Properties["StatusCode"].ToString());
    }

    [Fact]
    public async Task Exception_detail_is_logged_by_the_exception_handler()
    {
        await _client.GetAsync("/boom");

        // The request log only carries the status; the exception is in the handler's own entry.
        Assert.Null(RequestLogFor("/boom").Exception);
        Assert.Single(_sink.All, e => e.Exception is InvalidOperationException { Message: "Unexpected." });
    }

    private sealed class CollectingSink : ILogEventSink
    {
        private readonly ConcurrentQueue<LogEvent> _events = new();

        public IEnumerable<LogEvent> All => _events;

        public IEnumerable<LogEvent> Events => _events.Where(e => e.MessageTemplate.Text.StartsWith("HTTP ", StringComparison.Ordinal));

        public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);
    }
}
