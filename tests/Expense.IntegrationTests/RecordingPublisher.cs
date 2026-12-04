using System.Collections.Concurrent;
using BuildingBlocks.Application.Messaging;

namespace Expense.IntegrationTests;

/// <summary>Stands in for RabbitMQ: the outbox dispatcher publishes here.</summary>
public sealed class RecordingPublisher : IMessagePublisher
{
    public ConcurrentQueue<(string Exchange, string RoutingKey, MessageEnvelope Message)> Published { get; } = new();

    public Task PublishAsync(string exchange, string routingKey, MessageEnvelope message, CancellationToken cancellationToken)
    {
        Published.Enqueue((exchange, routingKey, message));
        return Task.CompletedTask;
    }

    public async Task<MessageEnvelope> WaitForAsync(string routingKey, Guid expenseId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            var match = Published.FirstOrDefault(p =>
                p.RoutingKey == routingKey &&
                p.Message.Payload.GetProperty("expenseId").GetGuid() == expenseId);
            if (match.Message is not null)
            {
                return match.Message;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"No '{routingKey}' message was published for expense {expenseId}.");
    }
}
