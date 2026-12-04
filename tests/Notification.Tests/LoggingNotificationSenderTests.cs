using Microsoft.Extensions.Logging;
using Notification.Domain;
using Notification.Infrastructure.Sending;

namespace Notification.Tests;

public class LoggingNotificationSenderTests
{
    private sealed class RecordingLogger : ILogger<LoggingNotificationSender>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Lines.Add(formatter(state, exception));
            if (state is IEnumerable<KeyValuePair<string, object?>> properties)
            {
                Lines.AddRange(properties.Select(p => $"{p.Key}={p.Value}"));
            }
        }
    }

    [Fact]
    public async Task Log_contains_identifiers_but_no_personal_data()
    {
        var logger = new RecordingLogger();
        var expenseId = Guid.NewGuid();
        var requesterId = Guid.NewGuid();
        var message = new NotificationMessage(
            Guid.NewGuid(),
            NotificationKind.ExpenseRejected,
            Recipient.User(requesterId),
            "Your expense request was rejected: 250.00 USD",
            "Dear Ayşe Yılmaz, your Travel expense has been rejected. Reason: Hotel invoice is missing",
            expenseId);

        await new LoggingNotificationSender(logger).SendAsync(message, CancellationToken.None);

        var log = string.Join('\n', logger.Lines);
        Assert.Contains(expenseId.ToString(), log, StringComparison.Ordinal);
        Assert.Contains(requesterId.ToString(), log, StringComparison.Ordinal);
        Assert.Contains("ExpenseRejected", log, StringComparison.Ordinal);
        Assert.DoesNotContain("Ayşe", log, StringComparison.Ordinal);
        Assert.DoesNotContain("Hotel invoice", log, StringComparison.Ordinal);
    }
}
