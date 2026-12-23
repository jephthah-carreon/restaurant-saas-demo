using Demo.Integrations.Payments;
using Demo.Platform.Payments;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;

namespace Demo.UnitTests.Payments;

/// <summary>Which provider a host gets, and where the test provider is refused.</summary>
public sealed class PaymentGatewayRegistrationTests
{
    [Theory]
    [InlineData("Development", null)]
    [InlineData("Testing", null)]
    [InlineData("Production", "true")]
    public void The_test_provider_starts_in_development_tests_and_demo_mode(string environment, string? demo) =>
        Gateway("Test", environment, demo).Provider.ShouldBe(PaymentProviders.Test);

    [Theory]
    [InlineData("Production", null)]
    [InlineData("Production", "false")]
    [InlineData("Staging", null)]
    public void The_test_provider_is_refused_anywhere_else(string environment, string? demo) =>
        Should.Throw<InvalidOperationException>(() => Gateway("Test", environment, demo))
            .Message.ShouldContain("Payments:Provider");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Stripe")]
    [InlineData("stripe")]
    public void Stripe_is_used_unless_another_is_named(string? provider) =>
        Gateway(provider, "Production", null).Provider.ShouldBe(PaymentProviders.Stripe);

    [Fact]
    public void An_unknown_provider_stops_the_host() =>
        Should.Throw<InvalidOperationException>(() => Gateway("Paypal", "Development", null)).Message.ShouldContain("Paypal");

    private static IPaymentGateway Gateway(string? provider, string environment, string? demo)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Payments:Provider", provider), new("Demo:Enabled", demo)])
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddPaymentGateway(configuration, new HostingEnvironment { EnvironmentName = environment });
        return services.BuildServiceProvider().GetRequiredService<IPaymentGateway>();
    }
}
