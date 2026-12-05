using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Web.Authentication;
using BuildingBlocks.Web.Correlation;
using BuildingBlocks.Web.Errors;
using BuildingBlocks.Web.Security;
using BuildingBlocks.Web.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Serilog;
using Serilog.Extensions.Hosting;

namespace BuildingBlocks.Web;

public static class WebApplicationExtensions
{
    public const string ReadyTag = "ready";

    /// <summary>Request scoped context services shared by every API.</summary>
    public static IServiceCollection AddPlatformRequestContext(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton(TimeProvider.System);
        services.TryAddSingleton<ICorrelationContext, CorrelationContext>();
        services.AddScoped<RequestTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<RequestTenantContext>());
        services.AddScoped<ITenantContextSetter>(sp => sp.GetRequiredService<RequestTenantContext>());
        services.AddScoped<ICurrentUser, ClaimsCurrentUser>();
        services.AddTransient<CorrelationIdDelegatingHandler>();
        return services;
    }

    public static IServiceCollection AddPlatformErrorHandling(this IServiceCollection services)
    {
        services.TryAddSingleton<ICorrelationContext, CorrelationContext>();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Instance = context.HttpContext.Request.Path;
            context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
            var correlationId = context.HttpContext.RequestServices.GetService<ICorrelationContext>()?.CorrelationId;
            if (correlationId is not null)
            {
                context.ProblemDetails.Extensions["correlationId"] = correlationId;
            }
        });

        return services;
    }

    public static IHealthChecksBuilder AddPlatformHealthChecks(this IServiceCollection services) =>
        services.AddHealthChecks();

    /// <summary>
    /// Order matters: correlation first so that every later log line and error response carries it.
    /// The request log sits outside the exception handler, so it records the status code the client actually got.
    /// </summary>
    public static WebApplication UsePlatformMiddleware(this WebApplication app)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();

        if (app.Services.GetService<DiagnosticContext>() is not null)
        {
            app.UseSerilogRequestLogging();
        }

        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        return app;
    }

    public static IEndpointRouteBuilder MapPlatformHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(ReadyTag),
        }).AllowAnonymous();

        return endpoints;
    }
}
