using Azure.Monitor.OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;

namespace ConcertHub.Web.Payments;

// A dedicated OpenTelemetry pipeline: no HTTP instrumentation/scopes, bodies, headers,
// query strings, booking references, user identifiers, or token values are exported.
public sealed class PaymentSignals : IDisposable
{
    private readonly ILoggerFactory? factory;
    private readonly ILogger? azure;

    public PaymentSignals(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return;
        factory = LoggerFactory.Create(builder => builder.AddOpenTelemetry(options =>
        {
            options.SetResourceBuilder(ResourceBuilder.CreateEmpty().AddService("ConcertHub.Web"));
            options.IncludeScopes = false;
            options.IncludeFormattedMessage = false;
            options.AddAzureMonitorLogExporter(exporter =>
            {
                exporter.ConnectionString = connectionString;
                exporter.DisableOfflineStorage = true;
            });
        }));
        azure = factory.CreateLogger("ConcertHub.Payments");
    }

    public void Record(string concertId, bool approved)
    {
        azure?.Log(approved ? LogLevel.Information : LogLevel.Error,
            "{microsoft.custom_event.name} {Outcome} {Reason} {ConcertId}",
            approved ? "ConcertHub.PaymentApproved" : "ConcertHub.PaymentRejected",
            approved ? "approved" : "rejected",
            approved ? "demo-approved" : "payment-secret-invalid",
            concertId);
    }

    public void Dispose() => factory?.Dispose();
}
