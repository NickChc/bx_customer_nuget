using System.Text.Json.Serialization;

namespace BiznetX.Customer;

public sealed record MarketingStatusRequest(string Email, long ConsentContextRevision);

public sealed record MarketingStatus(
    [property: JsonRequired] long SourceVersion,
    [property: JsonRequired] long UnsubscribeVersion,
    [property: JsonRequired] DateTimeOffset? UnsubscribedAt,
    [property: JsonRequired] bool MarketingAllowed,
    [property: JsonRequired] bool UnsubscribeActive,
    [property: JsonRequired] bool IndependentlySuppressed
)
{
    public bool UsesMarketingDefault { get; init; }
}

public sealed record MarketingDefault(
    [property: JsonRequired] int Revision,
    [property: JsonRequired] bool Enabled,
    [property: JsonRequired] bool CanUpdate
);

public sealed record MarketingOptInRequest(
    long SourceVersion,
    string Email,
    long ConsentContextRevision,
    long ExpectedSourceVersion,
    long ExpectedUnsubscribeVersion,
    Guid EvidenceId,
    DateTimeOffset ConsentedAt,
    bool ExplicitConsent
);
