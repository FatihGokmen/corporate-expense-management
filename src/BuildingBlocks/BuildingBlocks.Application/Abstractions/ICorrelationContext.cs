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

/// <summary>
/// Stores the id in the async flow rather than in the instance. HttpClientFactory builds message
/// handlers in their own DI scope, so a per-scope value would not reach outgoing calls.
/// </summary>
public sealed class CorrelationContext : ICorrelationContext
{
    private static readonly AsyncLocal<string?> Current = new();

    public string? CorrelationId => Current.Value;

    public void SetCorrelationId(string correlationId) => Current.Value = correlationId;
}
