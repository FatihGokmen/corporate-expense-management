using BuildingBlocks.Application.Abstractions;
using Microsoft.AspNetCore.Http;
using Serilog.Context;

namespace BuildingBlocks.Web.Correlation;

/// <summary>
/// Reuses the incoming X-Correlation-ID or creates one, returns it in the response
/// and pushes it to the log context so every log line of the request carries it.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    private const int MaxLength = 64;

    public async Task InvokeAsync(HttpContext context, ICorrelationContext correlation)
    {
        var correlationId = ReadOrCreate(context);
        correlation.SetCorrelationId(correlationId);
        context.TraceIdentifier = correlationId;

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[PlatformHeaders.CorrelationId] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await next(context);
        }
    }

    private static string ReadOrCreate(HttpContext context)
    {
        var incoming = context.Request.Headers[PlatformHeaders.CorrelationId].ToString();

        // Accept caller supplied ids only when they are short and printable, to keep logs clean.
        return !string.IsNullOrWhiteSpace(incoming) && incoming.Length <= MaxLength && incoming.All(IsAllowed)
            ? incoming
            : Guid.NewGuid().ToString("N");
    }

    private static bool IsAllowed(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.';
}
