using Serilog.Core;
using Serilog.Events;

namespace BuildingBlocks.Web.Logging;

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
