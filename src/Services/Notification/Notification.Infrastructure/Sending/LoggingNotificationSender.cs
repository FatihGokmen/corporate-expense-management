using Microsoft.Extensions.Logging;
using Notification.Application.Abstractions;
using Notification.Domain;

namespace Notification.Infrastructure.Sending;

/// <summary>Mock channel: the notification is written to the log instead of being emailed.</summary>
public sealed partial class LoggingNotificationSender(ILogger<LoggingNotificationSender> logger) : INotificationSender
{
    public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        LogSent(logger, message.Recipient, message.ExpenseId, message.Subject, message.Body);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Notification sent to {Recipient} for expense {ExpenseId}: {Subject} | {Body}")]
    private static partial void LogSent(ILogger logger, Recipient recipient, Guid expenseId, string subject, string body);
}
