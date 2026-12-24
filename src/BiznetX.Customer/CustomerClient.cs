using System.Net.Http.Json;
using System.Text.Json;

namespace BiznetX.Customer;

public sealed class CustomerClient(HttpClient httpClient) : ICustomerClient
{
    private const string MarketingDefaultPath = "v1/email/marketing-default";

    public Task<MarketingDefault> GetMarketingDefaultAsync(
        CancellationToken cancellationToken = default
    ) =>
        SendAsync<MarketingDefault>(
            httpClient,
            HttpMethod.Get,
            MarketingDefaultPath,
            null,
            cancellationToken
        );

    public async Task<MarketingDefault> SetMarketingDefaultAsync(
        int expectedRevision,
        bool enabled,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expectedRevision);
        var result = await SendAsync<MarketingDefault>(
            httpClient,
            HttpMethod.Put,
            MarketingDefaultPath,
            new { expectedRevision, enabled },
            cancellationToken
        );
        if (
            result.Revision != expectedRevision + 1
            || result.Enabled != enabled
            || !result.CanUpdate
        )
            throw new JsonException(
                "BX Customer returned an inconsistent marketing default. Read the current setting before retrying."
            );
        return result;
    }

    public Task<MarketingStatus> GetMarketingStatusAsync(
        string customerId,
        MarketingStatusRequest request,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Email);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.ConsentContextRevision);
        return SendAsync<MarketingStatus>(
            httpClient,
            HttpMethod.Post,
            $"v1/email/customers/{Uri.EscapeDataString(customerId)}/marketing-status",
            request,
            cancellationToken
        );
    }

    public Task<MarketingPreferenceReceipt> RecordMarketingOptInAsync(
        string customerId,
        MarketingOptInRequest request,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Email);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.ConsentContextRevision);
        if (
            !request.ExplicitConsent
            || request.ConsentedAt == default
            || request.EvidenceId == Guid.Empty
            || request.ExpectedUnsubscribeVersion < 0
            || request.ExpectedSourceVersion < 0
            || request.SourceVersion <= request.ExpectedSourceVersion
        )
            throw new ArgumentException(
                "Supply current observed versions and a fresh explicit opt-in.",
                nameof(request)
            );
        return RecordPreferenceAsync(
            customerId,
            "marketing-opt-in",
            request.SourceVersion,
            request,
            cancellationToken
        );
    }

    public Task<MarketingPreferenceReceipt> RecordMarketingConsentAsync(
        string customerId,
        MarketingConsentRequest request,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Email);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.ConsentContextRevision);
        return RecordPreferenceAsync(
            customerId,
            "marketing-consent",
            request.SourceVersion,
            request,
            cancellationToken
        );
    }

    public Task<MarketingPreferenceReceipt> RecordPromotionsEligibilityAsync(
        string customerId,
        PromotionsEligibilityRequest request,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        return RecordPreferenceAsync(
            customerId,
            "promotions-eligibility",
            request.SourceVersion,
            request,
            cancellationToken
        );
    }

    private async Task<MarketingPreferenceReceipt> RecordPreferenceAsync(
        string customerId,
        string operation,
        long sourceVersion,
        object request,
        CancellationToken cancellationToken
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sourceVersion);
        var receipt = await SendAsync<MarketingPreferenceReceipt>(
            httpClient,
            HttpMethod.Put,
            $"v1/email/customers/{Uri.EscapeDataString(customerId)}/{operation}",
            request,
            cancellationToken
        );
        if (receipt.SourceVersion != sourceVersion || receipt.PreferenceRevision < 1)
            throw new JsonException(
                "BX Customer returned an invalid marketing preference receipt."
            );
        return receipt;
    }

    public Task<CustomerProfile> IdentifyAsync(
        string customerId,
        IdentifyCustomerRequest request,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);
        ArgumentNullException.ThrowIfNull(request);
        return SendAsync<CustomerProfile>(
            httpClient,
            HttpMethod.Put,
            $"v1/customers/{Uri.EscapeDataString(customerId)}",
            request,
            cancellationToken
        );
    }

    public Task<EventReceipt> TrackAsync(
        TrackEventRequest request,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.EventId == Guid.Empty)
            throw new ArgumentException(
                "Generate an event ID once and preserve it when retrying.",
                nameof(request)
            );
        ArgumentException.ThrowIfNullOrWhiteSpace(request.CustomerId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);
        return SendAsync<EventReceipt>(
            httpClient,
            HttpMethod.Post,
            "v1/events",
            request,
            cancellationToken
        );
    }

    internal static async Task<T> SendAsync<T>(
        HttpClient httpClient,
        HttpMethod method,
        string path,
        object? payload,
        CancellationToken cancellationToken
    )
    {
        using var request = new HttpRequestMessage(method, path)
        {
            Content = payload is null ? null : JsonContent.Create(payload),
        };
        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            Problem? problem = null;
            try
            {
                problem = await response.Content.ReadFromJsonAsync<Problem>(cancellationToken);
            }
            catch (JsonException)
            { /* Reverse proxies may return non-JSON errors. */
            }
            throw new CustomerApiException(
                response.StatusCode,
                problem?.Title ?? "BX Customer request failed.",
                problem?.Detail,
                problem?.TraceId
            );
        }
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
            ?? throw new JsonException("BX Customer returned an empty response.");
    }

    private sealed record Problem(string? Title, string? Detail, string? TraceId);
}
