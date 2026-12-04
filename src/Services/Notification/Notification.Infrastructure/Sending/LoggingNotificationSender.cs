using Microsoft.Extensions.Logging;
using Notification.Application.Abstractions;
using Notification.Domain;

namespace Notification.Infrastructure.Sending;

/// <summary>
/// Mock channel: records that a notification was sent instead of emailing it. Only identifiers are logged;
/// the subject and body contain personal data (names, rejection reasons) and stay out of the logs.
/// </summary>
public sealed partial class LoggingNotificationSender(ILogger<LoggingNotificationSender> logger) : INotificationSender
{
    public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        LogSent(logger, message.Kind, message.Recipient, message.ExpenseId, message.TenantId);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Notification {NotificationKind} sent to {Recipient} for expense {ExpenseId} (tenant {TenantId})")]
    private static partial void LogSent(ILogger logger, NotificationKind notificationKind, Recipient recipient, Guid expenseId, Guid tenantId);
}
