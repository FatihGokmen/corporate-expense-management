using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Serilog;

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
