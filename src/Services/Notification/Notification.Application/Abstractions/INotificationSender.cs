using Notification.Domain;

namespace Notification.Application.Abstractions;

public interface INotificationSender
{
    Task SendAsync(NotificationMessage message, CancellationToken cancellationToken);
}
