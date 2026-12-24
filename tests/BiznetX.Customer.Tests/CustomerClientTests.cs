using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace BiznetX.Customer.Tests;

public sealed class CustomerClientTests
{
    private const string TEST_KEY = "test-project-key-with-at-least-32-characters";

    [Fact]
    public async Task Marketing_default_reads_and_writes_only_the_authorized_workspace()
    {
        var count = 0;
        using var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(
                count++ == 0
                    ? new MarketingDefault(2, true, true)
                    : new MarketingDefault(3, false, true)
            ),
        });
        using var services = CreateServices(handler);
        var client = services.GetRequiredService<ICustomerClient>();
        var current = await client.GetMarketingDefaultAsync();
        Assert.True(current.Enabled);
        Assert.Equal(HttpMethod.Get, handler.Method);
        Assert.Null(handler.Body);
        Assert.Equal(
            "https://customer.example.test/prefix/v1/email/marketing-default",
            handler.Uri!.AbsoluteUri
        );
        Assert.Equal(
            new MarketingDefault(3, false, true),
            await client.SetMarketingDefaultAsync(current.Revision, false)
        );
        Assert.Equal(HttpMethod.Put, handler.Method);
        Assert.Equal($"Bearer {TEST_KEY}", handler.Authorization);
        var body = JsonSerializer.Deserialize<JsonElement>(handler.Body!);
        Assert.Equal(2, body.GetProperty("expectedRevision").GetInt32());
        Assert.False(body.GetProperty("enabled").GetBoolean());
        Assert.Equal(2, body.EnumerateObject().Count());
        await Assert.ThrowsAsync<JsonException>(() => client.SetMarketingDefaultAsync(3, true));
    }

    [Fact]
    public async Task Marketing_status_rejects_partial_responses_instead_of_assuming_no_withdrawal()
    {
        using var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { sourceVersion = 5, marketingAllowed = true }),
        });
        using var services = CreateServices(handler);
        await Assert.ThrowsAsync<JsonException>(
            () =>
                services
                    .GetRequiredService<ICustomerClient>()
                    .GetMarketingStatusAsync("user@42", new("person@example.test", 3))
        );
    }

    [Fact]
    public async Task Marketing_reconciliation_and_opt_in_preserve_observed_versions_and_evidence()
    {
        var reads = 0;
        using var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content =
                reads++ == 0
                    ? JsonContent.Create(new MarketingStatus(5, 2, null, true, true, false))
                    : JsonContent.Create(new MarketingPreferenceReceipt(6, 7, false)),
        });
        using var services = CreateServices(handler);
        var client = services.GetRequiredService<ICustomerClient>();
        var status = await client.GetMarketingStatusAsync("user@42", new("person@example.test", 3));
        Assert.True(status.UnsubscribeActive);
        Assert.EndsWith("/user%4042/marketing-status", handler.Uri!.AbsoluteUri);
        var choice = new MarketingOptInRequest(
            6,
            "person@example.test",
            3,
            status.SourceVersion,
            status.UnsubscribeVersion,
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            true
        );
        await client.RecordMarketingOptInAsync("user@42", choice);
        Assert.Equal(HttpMethod.Put, handler.Method);
        Assert.Equal($"Bearer {TEST_KEY}", handler.Authorization);
        Assert.EndsWith("/user%4042/marketing-opt-in", handler.Uri!.AbsoluteUri);
        Assert.Equal(
            choice,
            JsonSerializer.Deserialize<MarketingOptInRequest>(
                handler.Body!,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)
            )
        );
    }

    [Fact]
    public async Task Identify_uses_versioned_route_auth_and_camel_case_json()
    {
        using var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(
                new
                {
                    externalId = "user@42",
                    email = "person@example.test",
                    attributes = new { tier = "gold" },
                    createdAt = DateTimeOffset.UtcNow,
                    updatedAt = DateTimeOffset.UtcNow,
                }
            ),
        });
        using var services = CreateServices(handler);
        var result = await services
            .GetRequiredService<ICustomerClient>()
            .IdentifyAsync(
                "user@42",
                new("person@example.test", new Dictionary<string, object?> { ["tier"] = "gold" })
            );
        Assert.Equal("user@42", result.ExternalId);
        Assert.Equal(HttpMethod.Put, handler.Method);
        Assert.Equal(
            "https://customer.example.test/prefix/v1/customers/user%4042",
            handler.Uri!.AbsoluteUri
        );
        Assert.Equal($"Bearer {TEST_KEY}", handler.Authorization);
        var body = JsonSerializer.Deserialize<JsonElement>(handler.Body!);
        Assert.Equal("gold", body.GetProperty("attributes").GetProperty("tier").GetString());
        Assert.Equal("person@example.test", body.GetProperty("email").GetString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Marketing_writes_use_the_workspace_key_and_preserve_exact_outbox_inputs(
        bool consent
    )
    {
        using var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(
                new
                {
                    sourceVersion = 42,
                    preferenceRevision = 7,
                    duplicate = true,
                }
            ),
        });
        using var services = CreateServices(handler);
        var client = services.GetRequiredService<ICustomerClient>();
        var result = consent
            ? await client.RecordMarketingConsentAsync(
                "user@42",
                new(42, "person@example.test", 9, false)
            )
            : await client.RecordPromotionsEligibilityAsync("user@42", new(42, null));
        Assert.Equal(new MarketingPreferenceReceipt(42, 7, true), result);
        Assert.Equal(HttpMethod.Put, handler.Method);
        var operation = consent ? "marketing-consent" : "promotions-eligibility";
        Assert.Equal(
            $"https://customer.example.test/prefix/v1/email/customers/user%4042/{operation}",
            handler.Uri!.AbsoluteUri
        );
        Assert.Equal($"Bearer {TEST_KEY}", handler.Authorization);
        var body = JsonSerializer.Deserialize<JsonElement>(handler.Body!);
        Assert.Equal(42, body.GetProperty("sourceVersion").GetInt64());
        if (consent)
        {
            Assert.False(body.GetProperty("marketingAllowed").GetBoolean());
            Assert.Equal(9, body.GetProperty("consentContextRevision").GetInt64());
            Assert.Equal("person@example.test", body.GetProperty("email").GetString());
        }
        else
        {
            Assert.Equal(JsonValueKind.Null, body.GetProperty("promotionsEligible").ValueKind);
            Assert.Equal(2, body.EnumerateObject().Count());
        }
    }

    [Theory]
    [InlineData("{\"sourceVersion\":9,\"preferenceRevision\":3,\"duplicate\":false}")]
    [InlineData("{\"sourceVersion\":10,\"preferenceRevision\":0,\"duplicate\":false}")]
    [InlineData("{\"sourceVersion\":10,\"preferenceRevision\":3}")]
    public async Task Marketing_writes_require_a_valid_matching_receipt(string json)
    {
        using var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json),
        });
        using var services = CreateServices(handler);
        await Assert.ThrowsAsync<JsonException>(
            () =>
                services
                    .GetRequiredService<ICustomerClient>()
                    .RecordPromotionsEligibilityAsync("person", new(10, false))
        );
    }

    [Fact]
    public async Task Track_preserves_caller_id_and_reports_duplicate_receipts()
    {
        var eventId = Guid.NewGuid();
        using var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { eventId, duplicate = true }),
        });
        using var services = CreateServices(handler);
        var result = await services
            .GetRequiredService<ICustomerClient>()
            .TrackAsync(
                new(
                    eventId,
                    "player-1",
                    "casino.deposit.completed",
                    Properties: new Dictionary<string, object?> { ["amountMinor"] = 1500 }
                )
            );
        Assert.True(result.Duplicate);
        Assert.Equal(eventId, result.EventId);
        Assert.Equal(
            eventId,
            JsonSerializer.Deserialize<JsonElement>(handler.Body!).GetProperty("eventId").GetGuid()
        );
        Assert.Equal(HttpMethod.Post, handler.Method);
    }

    [Fact]
    public async Task Conflict_retains_status_and_problem_details()
    {
        using var handler = new RecordingHandler(_ => new HttpResponseMessage(
            HttpStatusCode.Conflict
        )
        {
            Content = JsonContent.Create(
                new
                {
                    title = "Event ID already used",
                    detail = "Use the original payload.",
                    traceId = "trace-42",
                }
            ),
        });
        using var services = CreateServices(handler);
        var exception = await Assert.ThrowsAsync<CustomerApiException>(
            () =>
                services
                    .GetRequiredService<ICustomerClient>()
                    .TrackAsync(new(Guid.NewGuid(), "user-1", "signup"))
        );
        Assert.Equal(HttpStatusCode.Conflict, exception.StatusCode);
        Assert.Equal("trace-42", exception.TraceId);
        Assert.Equal("Use the original payload.", exception.Detail);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Permanent_processing_block_preserves_410_and_never_retries(bool track)
    {
        const string TITLE = "Customer processing is permanently blocked.";
        var calls = 0;
        using var handler = new RecordingHandler(_ =>
        {
            calls++;
            return new HttpResponseMessage(HttpStatusCode.Gone)
            {
                Content = JsonContent.Create(
                    new
                    {
                        status = 410,
                        title = TITLE,
                        traceId = "processing-block-trace",
                    }
                ),
            };
        });
        using var services = CreateServices(handler);
        var client = services.GetRequiredService<ICustomerClient>();
        var exception = await Assert.ThrowsAsync<CustomerApiException>(async () =>
        {
            if (track)
                await client.TrackAsync(new(Guid.NewGuid(), "user-1", "signup"));
            else
                await client.IdentifyAsync("user-1", new());
        });
        Assert.Equal(HttpStatusCode.Gone, exception.StatusCode);
        Assert.Equal(TITLE, exception.Message);
        Assert.Equal("processing-block-trace", exception.TraceId);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Non_json_errors_still_expose_http_status()
    {
        using var handler = new RecordingHandler(_ => new HttpResponseMessage(
            HttpStatusCode.BadGateway
        )
        {
            Content = new StringContent("upstream unavailable"),
        });
        using var services = CreateServices(handler);
        var exception = await Assert.ThrowsAsync<CustomerApiException>(
            () => services.GetRequiredService<ICustomerClient>().IdentifyAsync("user-1", new())
        );
        Assert.Equal(HttpStatusCode.BadGateway, exception.StatusCode);
    }

    [Theory]
    [InlineData("http://customer.example.test/")]
    [InlineData("https://customer.example.test/prefix")]
    [InlineData("https://customer.example.test/?token=secret")]
    public void Invalid_base_urls_are_rejected(string url)
    {
        var services = new ServiceCollection();
        services.AddBxCustomer(options =>
        {
            options.BaseAddress = new Uri(url);
            options.ApiKey = TEST_KEY;
        });
        using var provider = services.BuildServiceProvider();
        Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<ICustomerClient>()
        );
    }

    [Fact]
    public async Task Cancellation_is_propagated()
    {
        using var handler = new RecordingHandler(token =>
        {
            token.ThrowIfCancellationRequested();
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var services = CreateServices(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () =>
                services
                    .GetRequiredService<ICustomerClient>()
                    .IdentifyAsync("user-1", new(), cancellation.Token)
        );
    }

    [Fact]
    public async Task Empty_event_id_is_rejected_before_transport()
    {
        using var handler = new RecordingHandler(_ =>
            throw new InvalidOperationException("Must not send")
        );
        using var services = CreateServices(handler);
        await Assert.ThrowsAsync<ArgumentException>(
            () =>
                services
                    .GetRequiredService<ICustomerClient>()
                    .TrackAsync(new(Guid.Empty, "user-1", "signup"))
        );
    }

    [Fact]
    public async Task Device_client_uses_a_separate_credential_and_retains_the_original_action_on_conflict()
    {
        const string secret =
            "bxdv_aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        var action = new DeviceActionContext(Guid.NewGuid(), Guid.NewGuid(), "login");
        var eventId = Guid.NewGuid();
        var visitorId = Guid.NewGuid();
        using var lookup = new RecordingHandler(_ =>
            new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(
                    new
                    {
                        eventId,
                        visitorId,
                        evidence = "token",
                        matcherVersion = 2,
                        hasBrowserProfile = true,
                        observedAt = DateTimeOffset.UtcNow,
                        possibleVisitorId = (Guid?)null,
                        hasLanguage = true,
                        hasTimeZone = false,
                        hasScreen = true,
                        reportedWebDriver = (bool?)null,
                    }
                ),
            }
        );
        var services = new ServiceCollection();
        services.AddBxCustomer(o => o.ApiKey = TEST_KEY);
        services
            .AddBxDeviceEvidence(o =>
            {
                o.BaseAddress = new Uri("https://device.example.test/api/");
                o.ApiKey = secret;
            })
            .ConfigurePrimaryHttpMessageHandler(() => lookup);
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<DeviceEvidenceClient>();
        var evidence = await client.LookupAsync(new(action, eventId));
        Assert.Equal(visitorId, evidence.VisitorId);
        Assert.True(evidence.HasScreen);
        Assert.True(evidence.HasBrowserProfile);
        Assert.False(evidence.HasTimeZone);
        Assert.Null(evidence.ReportedWebDriver);
        Assert.Equal("Bearer " + secret, lookup.Authorization);
        Assert.Equal("https://device.example.test/api/v1/device/lookup", lookup.Uri!.AbsoluteUri);
        var input = JsonSerializer.Deserialize<JsonElement>(lookup.Body!);
        Assert.Equal(
            action.SessionId,
            input.GetProperty("action").GetProperty("sessionId").GetGuid()
        );
        Assert.Equal(eventId, input.GetProperty("eventId").GetGuid());
        using var conflict = new RecordingHandler(_ =>
            new(HttpStatusCode.Conflict)
            {
                Content = JsonContent.Create(new { title = "Original action differs." }),
            }
        );
        using var http = new HttpClient(conflict)
        {
            BaseAddress = new Uri("https://device.example.test/"),
        };
        var binding = new DeviceAccountBinding(
            action,
            eventId,
            Guid.NewGuid(),
            "verified-customer"
        );
        var ex = await Assert.ThrowsAsync<CustomerApiException>(
            () => new DeviceEvidenceClient(http).BindAsync(binding)
        );
        Assert.Equal(HttpStatusCode.Conflict, ex.StatusCode);
        Assert.Equal("/v1/device/bindings", conflict.Uri!.AbsolutePath);
        Assert.Equal(
            binding.MutationId,
            JsonSerializer
                .Deserialize<JsonElement>(conflict.Body!)
                .GetProperty("mutationId")
                .GetGuid()
        );
    }

    [Fact]
    public async Task History_pages_preserve_the_original_window_selector_and_cursor()
    {
        using var handler = new RecordingHandler(_ =>
            new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(
                    new { ids = new[] { "customer-b" }, nextAfter = (string?)null }
                ),
            }
        );
        using var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://device.example.test/api/"),
        };
        var client = new DeviceEvidenceClient(http);
        var to = DateTimeOffset.UtcNow;
        var request = new DeviceHistoryQuery(
            to.AddDays(-7),
            to,
            VisitorId: Guid.NewGuid(),
            After: "customer-a",
            Limit: 1
        );
        var page = await client.HistoryAsync(request);
        Assert.Equal("customer-b", Assert.Single(page.Ids));
        Assert.Null(page.NextAfter);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("/api/v1/device/history", handler.Uri!.AbsolutePath);
        Assert.Equal(
            request,
            JsonSerializer.Deserialize<DeviceHistoryQuery>(
                handler.Body!,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(
            () => client.HistoryAsync(request with { CustomerId = "both" })
        );
    }

    private static ServiceProvider CreateServices(RecordingHandler handler)
    {
        var services = new ServiceCollection();
        services
            .AddBxCustomer(options =>
            {
                options.BaseAddress = new Uri("https://customer.example.test/prefix/");
                options.ApiKey = TEST_KEY;
            })
            .ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider();
    }

    private sealed class RecordingHandler(Func<CancellationToken, HttpResponseMessage> response)
        : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? Uri { get; private set; }
        public string? Authorization { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Method = request.Method;
            Uri = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            Body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return response(cancellationToken);
        }
    }
}
