using System.Text.Json;
using System.Text.Json.Serialization;

namespace BiznetX.Customer;

public sealed record IdentifyCustomerRequest(
    string? Email = null,
    IReadOnlyDictionary<string, object?>? Attributes = null
);

public sealed record TrackEventRequest(
    Guid EventId,
    string CustomerId,
    string Name,
    DateTimeOffset? OccurredAt = null,
    IReadOnlyDictionary<string, object?>? Properties = null
);

public sealed record CustomerProfile(
    string ExternalId,
    string? Email,
    JsonElement Attributes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
)
{
    public long ConsentContextRevision { get; init; }
}

public sealed record MarketingConsentRequest(
    long SourceVersion,
    string Email,
    long ConsentContextRevision,
    bool MarketingAllowed
);

public sealed record PromotionsEligibilityRequest(long SourceVersion, bool? PromotionsEligible);

public sealed record MarketingPreferenceReceipt(
    long SourceVersion,
    int PreferenceRevision,
    [property: JsonRequired] bool Duplicate
);

public sealed record EventReceipt(Guid EventId, bool Duplicate);
