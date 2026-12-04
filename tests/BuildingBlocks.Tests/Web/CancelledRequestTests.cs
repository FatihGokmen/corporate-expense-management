using BuildingBlocks.Web.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace BuildingBlocks.Tests.Web;

public class CancelledRequestTests
{
    private sealed class RecordingLogger : ILogger<GlobalExceptionHandler>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Levels.Add(logLevel);
    }

    private sealed class NoProblemDetails : IProblemDetailsService
    {
        public bool Written { get; private set; }

        public ValueTask WriteAsync(ProblemDetailsContext context)
        {
            Written = true;
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task Request_aborted_by_client_is_499_without_error_log_or_body()
    {
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var context = new DefaultHttpContext { RequestAborted = aborted.Token };
        var logger = new RecordingLogger();
        var problems = new NoProblemDetails();
        var handler = new GlobalExceptionHandler(problems, logger);

        var handled = await handler.TryHandleAsync(context, new OperationCanceledException(aborted.Token), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(499, context.Response.StatusCode);
        Assert.DoesNotContain(LogLevel.Error, logger.Levels);
        Assert.False(problems.Written);
    }
}
