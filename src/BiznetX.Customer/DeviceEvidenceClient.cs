namespace BiznetX.Customer;

public sealed record DeviceActionContext(Guid RequestId, Guid SessionId, string Action);

public sealed record DeviceLookup(DeviceActionContext Action, Guid EventId);

public sealed record DeviceAccountBinding(
    DeviceActionContext Action,
    Guid EventId,
    Guid MutationId,
    string CustomerId
);

public sealed record DeviceEvidence(
    Guid EventId,
    Guid VisitorId,
    string Evidence,
    int MatcherVersion,
    DateTimeOffset ObservedAt,
    Guid? PossibleVisitorId,
    bool HasLanguage,
    bool HasTimeZone,
    bool HasScreen,
    bool? ReportedWebDriver
);

public sealed record VerifiedDeviceAction(
    Guid EventId,
    Guid VisitorId,
    string CustomerId,
    string Action,
    DateTimeOffset ObservedAt,
    DateTimeOffset VerifiedAt,
    bool PreviouslySeenForAccount
);

/// <summary>Server-only retrieval and verified-action binding for a separately admitted device site.</summary>
public sealed class DeviceEvidenceClient(HttpClient httpClient)
{
    public Task<DeviceEvidence> LookupAsync(
        DeviceLookup lookup,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(lookup);
        Validate(lookup.Action, lookup.EventId);
        return CustomerClient.SendAsync<DeviceEvidence>(
            httpClient,
            HttpMethod.Post,
            "v1/device/lookup",
            lookup,
            cancellationToken
        );
    }

    public Task<VerifiedDeviceAction> BindAsync(
        DeviceAccountBinding binding,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(binding);
        Validate(binding.Action, binding.EventId);
        ArgumentException.ThrowIfNullOrWhiteSpace(binding.CustomerId);
        if (binding.MutationId == Guid.Empty)
            throw new ArgumentException("Retain an original binding UUID.", nameof(binding));
        return CustomerClient.SendAsync<VerifiedDeviceAction>(
            httpClient,
            HttpMethod.Post,
            "v1/device/bindings",
            binding,
            cancellationToken
        );
    }

    private static void Validate(DeviceActionContext action, Guid eventId)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (
            eventId == Guid.Empty
            || action.RequestId == Guid.Empty
            || action.SessionId == Guid.Empty
            || string.IsNullOrWhiteSpace(action.Action)
        )
            throw new ArgumentException("A complete original device action is required.");
    }
}
