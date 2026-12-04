using System.Text.Json;
using BuildingBlocks.Application.Messaging;
using Microsoft.Extensions.Logging;
using Notification.Application.Abstractions;
using Notification.Domain;

namespace Notification.Application.Handlers;

/// <summary>
/// Common flow for expense events: read the event, load the current expense from the Expense service,
/// build the notification and send it. A missing expense is not an error worth retrying.
/// </summary>
public abstract partial class ExpenseNotificationHandler<TEvent>(
    IExpenseClient expenses,
    INotificationSender sender,
    ILogger logger) : IMessageHandler
    where TEvent : class
{
    public abstract string MessageType { get; }

    public async Task HandleAsync(MessageEnvelope message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var integrationEvent = message.Payload.Deserialize<TEvent>(JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException($"Message {message.MessageId} has an empty payload.");
        var expenseId = ExpenseIdOf(integrationEvent);

        var expense = await expenses.GetAsync(message.TenantId, expenseId, cancellationToken);
        if (expense is null)
        {
            LogExpenseMissing(logger, expenseId, MessageType);
            return;
        }

        await sender.SendAsync(Compose(message.TenantId, integrationEvent, expense), cancellationToken);
    }

    protected abstract Guid ExpenseIdOf(TEvent integrationEvent);

    protected abstract NotificationMessage Compose(Guid tenantId, TEvent integrationEvent, ExpenseDetails expense);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Expense {ExpenseId} not found, {MessageType} notification skipped")]
    private static partial void LogExpenseMissing(ILogger logger, Guid expenseId, string messageType);
}
