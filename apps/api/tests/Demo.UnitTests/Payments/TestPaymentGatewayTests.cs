using Demo.Integrations.Payments;
using Demo.Platform.Payments;

namespace Demo.UnitTests.Payments;

public sealed class TestPaymentGatewayTests : PaymentGatewayContractTests
{
    protected override IPaymentGateway Gateway { get; } = new TestPaymentGateway();

    [Fact]
    public async Task Its_ids_cant_be_taken_for_a_real_providers()
    {
        var started = await Gateway.StartAsync(StripeCalls.Account(), Payment, Ct);

        started.ProviderPaymentId.ShouldStartWith("test_");
        started.PublicKey.ShouldBeNull();
    }
}
