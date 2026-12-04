using BuildingBlocks.Application.Abstractions;

namespace BuildingBlocks.Web.Correlation;

/// <summary>Forwards the current correlation id on outgoing HTTP calls to other services.</summary>
public sealed class CorrelationIdDelegatingHandler(ICorrelationContext correlation) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (correlation.CorrelationId is { } correlationId && !request.Headers.Contains(PlatformHeaders.CorrelationId))
        {
            request.Headers.Add(PlatformHeaders.CorrelationId, correlationId);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
