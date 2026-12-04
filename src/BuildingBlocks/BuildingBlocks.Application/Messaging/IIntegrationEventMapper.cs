using BuildingBlocks.Domain;

namespace BuildingBlocks.Application.Messaging;

/// <summary>An integration message that has to leave the service, decided from a domain event.</summary>
public sealed record OutboundMessage(string Exchange, string RoutingKey, string Type, object Payload);

/// <summary>
/// Each service decides which of its domain events become integration messages.
/// Returning null keeps the event internal.
/// </summary>
public interface IIntegrationEventMapper
{
    OutboundMessage? Map(IDomainEvent domainEvent, AggregateRoot source);
}
