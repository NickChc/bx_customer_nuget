# BiznetX.Customer

Use BX Customer from a .NET 8 or later backend. Identify customers, track business events, and look up and bind device observations collected by your application. BX Customer evaluates workflows after event ingestion.

## Install and configure

Install this version from your configured package source (NuGet.org after publication):

```sh
dotnet add package BiznetX.Customer --version 0.2.0-preview.3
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

## Handle retries in your application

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

The preview.3 build adds `DeviceEvidenceClient.HistoryAsync(new DeviceHistoryQuery(from, to, CustomerId: customerId), cancellationToken)`. Supply `VisitorId: visitorId` instead to list linked customers. Read all `Ids` and repeat with the returned `NextAfter` as `After` until null, keeping the original time window. The existing public preview.2 supports the same operation via direct HTTP once the receiver is upgraded. See **Device observations** in the application integration guide for retention and evidence semantics.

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
