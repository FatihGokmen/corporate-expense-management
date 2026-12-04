using System.Text.Json;
using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Messaging;
using BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>
/// Turns domain events raised by aggregates into outbox rows during SaveChanges, so the business change
/// and the message are committed (or rolled back) together.
/// </summary>
public sealed class DomainEventsToOutboxInterceptor(
    IIntegrationEventMapper mapper,
    ICorrelationContext correlation,
    TimeProvider timeProvider) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        WriteOutbox(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        WriteOutbox(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void WriteOutbox(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var aggregates = context.ChangeTracker.Entries<AggregateRoot>()
            .Select(e => e.Entity)
            .Where(a => a.DomainEvents.Count > 0)
            .ToList();

        foreach (var aggregate in aggregates)
        {
            foreach (var domainEvent in aggregate.DomainEvents)
            {
                if (mapper.Map(domainEvent, aggregate) is not { } message)
                {
                    continue;
                }

                context.Set<OutboxMessage>().Add(new OutboxMessage
                {
                    Exchange = message.Exchange,
                    RoutingKey = message.RoutingKey,
                    Type = message.Type,
                    Payload = JsonSerializer.Serialize(message.Payload, JsonSerializerOptions.Web),
                    TenantId = aggregate is ITenantScoped scoped ? scoped.TenantId : Guid.Empty,
                    CorrelationId = correlation.CorrelationId,
                    OccurredAt = timeProvider.GetUtcNow().UtcDateTime,
                });
            }

            aggregate.ClearDomainEvents();
        }
    }
}
