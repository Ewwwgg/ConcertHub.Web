using ConcertHub.Web.Models;

namespace ConcertHub.Web.Payments;

public sealed class PaymentSimulator(IConfiguration configuration, ILogger<PaymentSimulator> logger, PaymentSignals signals)
{
    public const string SecretKey = "PaymentSettings:ApiSecretToken";

    public bool TrySimulate(Concert concert)
    {
        // The value is never sent to a provider, returned, logged, or used as a transaction ID.
        var candidate = configuration[SecretKey]?.Trim();
        var approved = candidate is { Length: > 0 }
            && !DefaultValues.Contains(candidate);
        if (approved)
            logger.LogInformation(new EventId(4100, "PaymentApproved"),
                "Demo payment approved for {ConcertId}. No funds moved.", concert.Id);
        else
            logger.LogError(new EventId(4101, "PaymentRejected"),
                "Demo payment rejected for {ConcertId}: payment-secret-invalid.", concert.Id);
        signals.Record(concert.Id, approved);
        return approved;
    }

    private static readonly HashSet<string> DefaultValues = new(StringComparer.OrdinalIgnoreCase)
    {
        "default", "demo-default", "changeme", "change-me", "replace-me", "your-secret-token"
    };
}
