using Demo.Platform.Payments;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Demo.Integrations.Payments;

public static class PaymentGatewayExtensions
{
    public const string ProviderKey = "Payments:Provider";

    /// <summary>
    /// Registers the gateway, with its webhooks if it sends any, named by <c>Payments:Provider</c> (<c>Stripe</c>, the default, or <c>Test</c>). The test one
    /// gives food away, so a host starts with it only in development, in tests and in demo mode (<c>Demo:Enabled</c>).
    /// </summary>
    public static IServiceCollection AddPaymentGateway(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        var provider = configuration[ProviderKey];
        if (string.IsNullOrWhiteSpace(provider) || provider.Equals(PaymentProviders.Stripe, StringComparison.OrdinalIgnoreCase))
        {
            services.AddHttpClient(StripePaymentGateway.HttpClientName, client => client.Timeout = StripePaymentGateway.Timeout);
            services.AddSingleton<IPaymentWebhooks, StripePaymentWebhooks>();
            return services.AddSingleton<IPaymentGateway, StripePaymentGateway>();
        }

        if (!provider.Equals(PaymentProviders.Test, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"{ProviderKey} must be Stripe or Test; it is {provider}.");
        }

        if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing") && !configuration.GetValue("Demo:Enabled", false))
        {
            throw new InvalidOperationException($"{ProviderKey} can be Test only in development, in tests and with Demo:Enabled.");
        }

        return services.AddSingleton<IPaymentGateway, TestPaymentGateway>();
    }
}
