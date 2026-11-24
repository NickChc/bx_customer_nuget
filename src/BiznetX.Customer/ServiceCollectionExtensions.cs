using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BiznetX.Customer;

public static class ServiceCollectionExtensions
{
    public static IHttpClientBuilder AddBxDeviceEvidence(
        this IServiceCollection services,
        Action<CustomerClientOptions> configure
    )
    {
        const string name = "BxCustomerDeviceEvidence";
        services
            .AddOptions<CustomerClientOptions>(name)
            .Configure(configure)
            .Validate(
                o =>
                    o.IsValid()
                    && o.BaseAddress.Scheme == Uri.UriSchemeHttps
                    && o.ApiKey.Length == 69
                    && o.ApiKey.StartsWith("bxdv_", StringComparison.Ordinal)
                    && o.ApiKey[5..].All(char.IsAsciiHexDigit),
                "Use a private HTTPS device endpoint and its dedicated site credential."
            )
            .ValidateOnStart();
        return services
            .AddHttpClient<DeviceEvidenceClient>(
                (provider, client) =>
                {
                    var options = provider
                        .GetRequiredService<IOptionsMonitor<CustomerClientOptions>>()
                        .Get(name);
                    client.BaseAddress = options.BaseAddress;
                    client.Timeout = options.Timeout;
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                        "Bearer",
                        options.ApiKey
                    );
                }
            )
            .ConfigurePrimaryHttpMessageHandler(
                () => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }
            );
    }

    public static IHttpClientBuilder AddBxCustomer(
        this IServiceCollection services,
        Action<CustomerClientOptions> configure
    )
    {
        services
            .AddOptions<CustomerClientOptions>()
            .Configure(configure)
            .Validate(
                options => options.IsValid(),
                "Use HTTPS (or loopback HTTP), a base URL ending in /, a 32–256 character API key without whitespace, and a timeout up to five minutes."
            )
            .ValidateOnStart();
        return services
            .AddHttpClient<ICustomerClient, CustomerClient>(
                (provider, client) =>
                {
                    var options = provider
                        .GetRequiredService<IOptions<CustomerClientOptions>>()
                        .Value;
                    client.BaseAddress = options.BaseAddress;
                    client.Timeout = options.Timeout;
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                        "Bearer",
                        options.ApiKey
                    );
                }
            )
            .ConfigurePrimaryHttpMessageHandler(
                () => new SocketsHttpHandler { AllowAutoRedirect = false }
            );
    }
}
