using System.Threading.RateLimiting;
using BuildingBlocks.Web;
using BuildingBlocks.Web.Logging;
using Gateway;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.UsePlatformSerilog("gateway");

builder.WebHost.ConfigureKestrel(kestrel =>
    kestrel.Limits.MaxRequestBodySize = builder.Configuration.GetValue("Gateway:MaxRequestBodyBytes", 1_048_576L));

builder.Services
    .AddPlatformRequestContext()
    .AddPlatformErrorHandling()
    .AddPlatformHealthChecks();

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddTransforms<ProxyTransforms>();

var permitsPerMinute = builder.Configuration.GetValue("Gateway:RequestsPerMinutePerIp", 100);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Health probes come from the orchestrator and must never be throttled.
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        context.Request.Path.StartsWithSegments("/health")
            ? RateLimitPartition.GetNoLimiter("health")
            : RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitsPerMinute, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

app.UsePlatformMiddleware();
app.UseRateLimiter();
app.UseMiddleware<InternalPathGuard>();

app.MapPlatformHealthChecks();
app.MapScalarApiReference("/scalar", options => options
    .WithTitle("Corporate Expense Management API")
    .AddDocument("expense", "Expense API", "/expense/openapi/v1.json", isDefault: true)
    .AddDocument("identity", "Identity API", "/identity/openapi/v1.json")
    .AddPreferredSecuritySchemes("Bearer"));
app.MapReverseProxy();

await app.RunAsync();

/// <summary>Entry point, visible to integration tests.</summary>
public partial class Program;
