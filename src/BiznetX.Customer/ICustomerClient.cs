namespace BiznetX.Customer;

public interface ICustomerClient
{
    Task<MarketingDefault> GetMarketingDefaultAsync(
        CancellationToken cancellationToken = default
    ) =>
        throw new NotSupportedException(
            "This client does not implement workspace marketing defaults."
        );
    Task<MarketingDefault> SetMarketingDefaultAsync(
        int expectedRevision,
        bool enabled,
        CancellationToken cancellationToken = default
    ) =>
        throw new NotSupportedException(
            "This client does not implement workspace marketing defaults."
        );

    Task<MarketingStatus> GetMarketingStatusAsync(
        string customerId,
        MarketingStatusRequest request,
        CancellationToken cancellationToken = default
    ) =>
        throw new NotSupportedException(
            "This customer client does not implement marketing resubscription."
        );

    Task<MarketingPreferenceReceipt> RecordMarketingOptInAsync(
        string customerId,
        MarketingOptInRequest request,
        CancellationToken cancellationToken = default
    ) =>
        throw new NotSupportedException(
            "This customer client does not implement marketing resubscription."
        );

    Task<MarketingPreferenceReceipt> RecordMarketingConsentAsync(
        string customerId,
        MarketingConsentRequest request,
        CancellationToken cancellationToken = default
    ) =>
        throw new NotSupportedException(
            "This customer client does not implement marketing consent sync."
        );
    Task<MarketingPreferenceReceipt> RecordPromotionsEligibilityAsync(
        string customerId,
        PromotionsEligibilityRequest request,
        CancellationToken cancellationToken = default
    ) =>
        throw new NotSupportedException(
            "This customer client does not implement promotions eligibility sync."
        );
    Task<CustomerProfile> IdentifyAsync(
        string customerId,
        IdentifyCustomerRequest request,
        CancellationToken cancellationToken = default
    );
    Task<EventReceipt> TrackAsync(
        TrackEventRequest request,
        CancellationToken cancellationToken = default
    );
}
