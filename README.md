# BiznetX.Customer

Use BX Customer from a .NET 8 or later backend. Identify customers, track business events, and look up and bind device observations collected by your application. BX Customer evaluates workflows after event ingestion.

## Install and configure

Install version 0.5.0 from the feed carrying your release or from the locally supplied package.

```sh
dotnet add package BiznetX.Customer --version 0.5.0
```

In ASP.NET Core, set `BxCustomer__BaseAddress` to your installation's API base URL, including the trailing slash, and supply `BxCustomer__ApiKey` from your server's secret store. Use a project integration key for the destination workspace. Use HTTPS outside loopback and keep the key on the server.

```csharp
using BiznetX.Customer;

builder.Services.AddBxCustomer(options =>
{
    options.BaseAddress = new Uri(builder.Configuration["BxCustomer:BaseAddress"]!);
    options.ApiKey = builder.Configuration["BxCustomer:ApiKey"]!;
});
```

## Identify a customer and track an event

Inject `ICustomerClient` into your application service. Use a stable customer ID from your application. The following example sets a profile attribute and reports a custom event. Pass the event UUID and original occurrence time saved with the business operation.

```csharp
using BiznetX.Customer;

static async Task ReportPurchaseAsync(
    ICustomerClient client, string customerId, Guid eventId,
    DateTimeOffset occurredAt, CancellationToken cancellationToken)
{
    await client.IdentifyAsync(customerId, new IdentifyCustomerRequest(
        Attributes: new Dictionary<string, object?> { ["language"] = "en" }),
        cancellationToken);

    await client.TrackAsync(new TrackEventRequest(
        eventId, customerId, "purchase.completed", occurredAt,
        new Dictionary<string, object?> { ["amountMinor"] = 2500, ["currency"] = "EUR" }),
        cancellationToken);
}
```

Customer IDs and event names must start with an ASCII letter or digit and can contain up to 128 letters, digits, or `_ . : @ -`. Attributes and event properties each accept a JSON object up to 16 KiB with up to 100 top-level keys. Identify merges top-level attributes. An explicit null attribute value removes that key. Omitting attributes or email preserves existing values.

## Workspace marketing default (0.5.0)

The default API requires migration 081. Upgrade through migration 083 for the address history rules below. Read with the workspace ingestion key. Only the key authorized by the owner in **Workspace settings → Marketing preferences** can change the default.

```csharp
var policy = await client.GetMarketingDefaultAsync(ct);
// Only on an authorized request to change the workspace setting.
if (policy.CanUpdate && policy.Enabled != requestedDefault)
    policy = await client.SetMarketingDefaultAsync(policy.Revision, requestedDefault, ct);
```

On conflict or an uncertain result, read the current setting and review the change. Never overwrite the owner's newer decision automatically. Keep inherited choices separate from explicit opt-ins and withdrawals. Marketing status exposes `UsesMarketingDefault`. The workspace starts on for customers without a recorded choice, including after an address change with migration 083. Explicit grants remain address-bound. A default is never proof of consent or authority to release an unsubscribe. See the Application integration guide for rollout and reconciliation.

## Marketing consent and promotions eligibility (0.3.0)

Use the workspace ingestion key and a 0.3.0 or later package built for the upgraded API. For installations still using 0.2.0, use the upgraded HTTP API directly or upgrade the SDK. Existing custom implementations of `ICustomerClient` can continue to identify and track. Implement the two new methods before using those adapters for marketing sync. Keep each choice with its address-specific evidence. Identify returns a `ConsentContextRevision`; store it with the address at the time of the choice. Address changes and operator replacements invalidate old consent contexts.

```csharp
// Example values from two separately persisted outbox entries.
var choice = new MarketingConsentRequest(12, "person@example.test", 3, true);
await client.RecordMarketingConsentAsync("42", choice, ct);
var restriction = new PromotionsEligibilityRequest(7, false);
await client.RecordPromotionsEligibilityAsync("42", restriction, ct);

// If the first response was lost, retry the same saved entry.
var receipt = await client.RecordMarketingConsentAsync("42", choice, ct);
```

Use a higher consent source version with `MarketingAllowed = false` for withdrawal. A restriction release sends only `PromotionsEligible = true`. Explicit null reports unknown eligibility. Versions increase per workspace, customer and field across all writers. Commit them with the business change and deliver withdrawals before releases. HTTP 200 confirms the original preference revision, including duplicate acknowledgments. After 409, compare current authoritative evidence and abandon superseded work. Never rebase an old grant. See **Documentation → Application integration → Sync marketing consent and promotions eligibility** for the exact HTTP payloads, workspace policy and historical reconciliation.

## Explicit re-subscription and unsubscribe notifications (0.4.0)

Upgrade the API and all workers through migration 080 first. Use a supplied package until the release is available. See **Documentation → Application integration → Sync marketing consent and promotions eligibility** for the authoritative wire contract and recovery steps. Custom clients must implement the additional methods before using them.

```csharp
var status = await client.GetMarketingStatusAsync("42", new("person@example.test", 3), ct);
// Only when the person explicitly confirms this exact email, persist the evidence and choice.
var choice = new MarketingOptInRequest(13, "person@example.test", 3,
    status.SourceVersion, status.UnsubscribeVersion, evidenceId, consentedAt, true);
await client.RecordMarketingOptInAsync("42", choice, ct);

// In your HTTPS receiver, verify the original bytes and single-valued Bx-* headers.
var item = UnsubscribeWebhook.Verify(rawBytes, timestamp, eventId, signature,
    Convert.FromBase64String(signingKey), workspaceId, DateTimeOffset.UtcNow);
```

Reject a null verification result. Persist a unique workspace and event ID in a durable inbox before acknowledging. Reconcile local decisions against current status and address history before changing the switch. Never use a default or backfill as explicit evidence. On a conflict, read current state and obtain a new user decision if needed.

## Handle event retries in your application

Store the event UUID, timestamp and complete payload in your application's durable outbox before the first send. The SDK makes one application-level attempt per call. Inspect `CustomerApiException.StatusCode`, `Detail` and `TraceId` for HTTP failures.

| Result                                       | What to do                                                                                         |
| -------------------------------------------- | -------------------------------------------------------------------------------------------------- |
| Successful event receipt                     | Mark the event delivered, including when `Duplicate` is true.                                      |
| Timeout, lost response, 429 or transient 5xx | Retry with backoff using the original UUID and identical payload.                                  |
| 404 while tracking                           | Verify the workspace and identify the customer there before retrying.                              |
| 409                                          | The UUID already identifies different content. Investigate the outbox entry.                       |
| 410                                          | The customer has a permanent processing block. Stop sending profiles and events for that identity. |
| Validation or authentication error           | Correct the input or credentials before retrying.                                                  |

In your BX Customer website, open **Documentation → Application integration** (`/docs/application-integration`) for key setup, workspace selection, the browser collector, and the registration-to-inbox test.

## Device evidence on staging

On an installation with the device pilot enabled, issue a **Device** key in the workspace's **Integration keys** screen. Set `BxDevice__BaseAddress` to the device API's HTTPS root with a trailing slash and `BxDevice__ApiKey` to that site's secret in your backend. Register the typed client alongside the ingestion client:

```csharp
builder.Services.AddBxDeviceEvidence(options =>
{
    options.BaseAddress = new Uri(builder.Configuration["BxDevice:BaseAddress"]!);
    options.ApiKey = builder.Configuration["BxDevice:ApiKey"]!;
});
```

Your first-party backend issues the challenge at `POST v1/device/challenges` and forwards the browser collector's submission to `POST v1/device/observations`. The Application integration guide includes the request bodies and cookie handling. The browser receives the observation event ID. The backend keeps both keys and the original action context.

Inject `DeviceEvidenceClient` to read the observation. Bind it after your application verifies the account action, for example after registration commits:

```csharp
var action = new DeviceActionContext(requestId, sessionId, "registration");
var evidence = await deviceClient.LookupAsync(
    new DeviceLookup(action, deviceEventId), cancellationToken);
var receipt = await deviceClient.BindAsync(
    new DeviceAccountBinding(action, evidence.EventId, mutationId, customerId),
    cancellationToken);
```

Use the request and session UUIDs saved when issuing the challenge and the stable customer ID from your verified action. Persist the binding mutation UUID before the first call and reuse all original inputs on retry. The device event ID and the registration business event ID are separate.

### Verified browser history

Version 0.2.0 includes `DeviceEvidenceClient.HistoryAsync(new DeviceHistoryQuery(from, to, CustomerId: customerId), cancellationToken)`. Supply `VisitorId: visitorId` instead to list linked customers. Read all `Ids` and repeat with the returned `NextAfter` as `After` until null, keeping the original time window. Version 0.2.0-preview.2 supports the same operation via direct HTTP once the receiver is upgraded. See **Device observations** in the application integration guide for retention and evidence semantics.

## Build from source

With the .NET 8 SDK or later, run these commands from the repository root:

```sh
dotnet restore tests/BiznetX.Customer.Tests --locked-mode
dotnet test tests/BiznetX.Customer.Tests -c Release --no-restore
dotnet pack src/BiznetX.Customer -c Release --no-restore -o artifacts
```

The package, including this README and its icon, is written to `artifacts/`. The Docker build also produces a package: `docker build --output type=local,dest=artifacts/docker .`.

## License

The SDK is distributed under the [MIT License](https://opensource.org/license/mit). A copy is included in the package.
