using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace BuildingBlocks.Web.Logging;

public static class SerilogExtensions
{
    /// <summary>Console + Seq logging. Every event carries the service name and the request's CorrelationId.</summary>
    public static WebApplicationBuilder UsePlatformSerilog(this WebApplicationBuilder builder, string serviceName)
    {
        builder.Services.AddSerilog((services, logger) =>
        {
            logger
                .ReadFrom.Configuration(builder.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Service", serviceName)
                .Enrich.With<SensitivePropertyMasker>()
                .WriteTo.Console(outputTemplate:
                    "[{Timestamp:HH:mm:ss} {Level:u3}] {Service} {CorrelationId} {Message:lj}{NewLine}{Exception}");

            var seqUrl = builder.Configuration["Seq:ServerUrl"];
            if (!string.IsNullOrWhiteSpace(seqUrl))
            {
                logger.WriteTo.Seq(seqUrl);
            }
        });

        return builder;
    }
}

/// <summary>Defence in depth: replaces values of log properties whose names look like secrets.</summary>
internal sealed class SensitivePropertyMasker : ILogEventEnricher
{
    private static readonly string[] SensitiveNames = ["password", "token", "secret", "authorization"];

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        foreach (var name in logEvent.Properties.Keys.ToList())
        {
            if (SensitiveNames.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase)))
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(name, new ScalarValue("***")));
            }
        }
    }
}
