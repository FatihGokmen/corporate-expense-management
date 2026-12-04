using System.Text.Json.Nodes;
using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Web;
using Yarp.ReverseProxy.Transforms;
using Yarp.ReverseProxy.Transforms.Builder;

namespace Gateway;

/// <summary>Transforms shared by every route.</summary>
public sealed class ProxyTransforms : ITransformProvider
{
    /// <summary>Route metadata key holding the public path prefix of a service, e.g. <c>/expense</c>.</summary>
    public const string PublicPrefixKey = "PublicPrefix";

    private const string ForwardedPrefixHeader = "X-Forwarded-Prefix";

    private const string OpenApiDocumentSuffix = "/openapi/v1.json";

    public void ValidateRoute(TransformRouteValidationContext context)
    {
    }

    public void ValidateCluster(TransformClusterValidationContext context)
    {
    }

    public void Apply(TransformBuilderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // X-Forwarded-* values from the client are replaced, never trusted. The prefix header is set
        // below from the route, because YARP would derive it from the gateway's own (empty) path base.
        context.UseDefaultForwarders = false;
        context.AddXForwardedFor();
        context.AddXForwardedHost();
        context.AddXForwardedProto();

        // The correlation middleware runs first, so the id exists even when the client sent none.
        context.AddRequestTransform(transform =>
        {
            var correlationId = transform.HttpContext.RequestServices.GetRequiredService<ICorrelationContext>().CorrelationId;
            if (correlationId is not null)
            {
                transform.ProxyRequest.Headers.Remove(PlatformHeaders.CorrelationId);
                transform.ProxyRequest.Headers.Add(PlatformHeaders.CorrelationId, correlationId);
            }

            return ValueTask.CompletedTask;
        });

        if (context.Route.Metadata?.TryGetValue(PublicPrefixKey, out var prefix) == true)
        {
            // The prefix is removed from the path, so tell the service where it is published.
            context.AddRequestHeader(ForwardedPrefixHeader, prefix, append: false);
            context.AddResponseTransform(transform => RewriteOpenApiServersAsync(transform, prefix));
        }
    }

    /// <summary>
    /// Services describe themselves with their own address (http://expense:8080), which a browser cannot reach.
    /// The document is rewritten to point at the gateway prefix, so "Try it" in Scalar goes through the gateway.
    /// </summary>
    private static async ValueTask RewriteOpenApiServersAsync(ResponseTransformContext transform, string prefix)
    {
        var request = transform.HttpContext.Request;
        if (transform.ProxyResponse is not { IsSuccessStatusCode: true } response
            || request.Path.Value?.EndsWith(OpenApiDocumentSuffix, StringComparison.OrdinalIgnoreCase) != true)
        {
            return;
        }

        var cancellationToken = transform.HttpContext.RequestAborted;
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        if (await JsonNode.ParseAsync(body, cancellationToken: cancellationToken) is not JsonObject document)
        {
            return;
        }

        document["servers"] = new JsonArray(new JsonObject { ["url"] = prefix });

        transform.SuppressResponseBody = true;
        transform.HttpContext.Response.ContentLength = null;
        transform.HttpContext.Response.ContentType = "application/json; charset=utf-8";
        await transform.HttpContext.Response.WriteAsync(document.ToJsonString(), cancellationToken);
    }
}
