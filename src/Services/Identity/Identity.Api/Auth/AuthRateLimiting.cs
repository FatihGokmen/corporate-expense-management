using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Identity.Api.Auth;

public sealed class AuthRateLimitSettings
{
    public const string SectionName = "RateLimiting:Auth";

    public int PermitLimit { get; set; } = 10;

    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);
}

/// <summary>
/// Limits credential guessing: a fixed number of token requests per client address and window.
/// The client address is the one resolved by the forwarded headers middleware, so behind the gateway
/// every caller still gets its own bucket.
/// </summary>
public static class AuthRateLimiting
{
    private static readonly PathString[] LimitedPaths = ["/connect/token", "/api/v1/auth"];

    public static IServiceCollection AddAuthRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection(AuthRateLimitSettings.SectionName).Get<AuthRateLimitSettings>() ?? new();

        services.AddSingleton<InternalCallMarker>();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = ((int)settings.Window.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
                return ValueTask.CompletedTask;
            };
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                if (!IsLimited(context))
                {
                    return RateLimitPartition.GetNoLimiter(string.Empty);
                }

                return RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = settings.PermitLimit,
                        Window = settings.Window,
                        QueueLimit = 0,
                    });
            });
        });

        return services;
    }

    private static bool IsLimited(HttpContext context)
    {
        if (!Array.Exists(LimitedPaths, path => context.Request.Path.StartsWithSegments(path, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        // The auth controller calls /connect/token itself; that sign-in was already counted.
        return !context.RequestServices.GetRequiredService<InternalCallMarker>().IsPresentOn(context.Request);
    }
}
