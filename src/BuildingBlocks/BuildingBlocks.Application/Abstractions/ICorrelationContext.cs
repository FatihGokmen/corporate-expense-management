namespace BuildingBlocks.Application.Abstractions;

/// <summary>
/// Carries the correlation id of the current unit of work (an HTTP request or a consumed message)
/// so it can be written to logs, outgoing HTTP calls and published messages.
/// </summary>
public interface ICorrelationContext
{
    string? CorrelationId { get; }

    void SetCorrelationId(string correlationId);
}

public sealed class CorrelationContext : ICorrelationContext
{
    public string? CorrelationId { get; private set; }

    public void SetCorrelationId(string correlationId) => CorrelationId = correlationId;
}
