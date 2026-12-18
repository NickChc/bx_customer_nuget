namespace BiznetX.Customer;

public interface ICustomerClient
{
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
