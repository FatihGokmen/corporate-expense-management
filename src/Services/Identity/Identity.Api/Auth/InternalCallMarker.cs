using System.Security.Cryptography;
using System.Text;

namespace Identity.Api.Auth;

/// <summary>
/// Marks the token requests this service sends to its own endpoint (login and refresh API), so a sign-in
/// is counted once by the rate limiter. The value is random per process and never leaves it.
/// </summary>
public sealed class InternalCallMarker
{
    public const string HeaderName = "X-Identity-Internal-Call";

    private readonly byte[] _value = Encoding.ASCII.GetBytes(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

    public string Value => Encoding.ASCII.GetString(_value);

    public bool IsPresentOn(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return request.Headers.TryGetValue(HeaderName, out var header)
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(header.ToString()), _value);
    }
}

/// <summary>Adds the marker to requests of <see cref="TokenEndpointClient"/>.</summary>
public sealed class InternalCallMarkerHandler(InternalCallMarker marker) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Remove(InternalCallMarker.HeaderName);
        request.Headers.Add(InternalCallMarker.HeaderName, marker.Value);
        return base.SendAsync(request, cancellationToken);
    }
}
