using System.Text.Json;

namespace BuildingBlocks.Application.Messaging;

/// <summary>Wire format of every integration message.</summary>
public sealed record MessageEnvelope(
    Guid MessageId,
    string Type,
    DateTime OccurredAt,
    Guid TenantId,
    string? CorrelationId,
    JsonElement Payload);

public static class MessageHeaders
{
    public const string CorrelationId = "x-correlation-id";
    public const string TenantId = "x-tenant-id";
}
