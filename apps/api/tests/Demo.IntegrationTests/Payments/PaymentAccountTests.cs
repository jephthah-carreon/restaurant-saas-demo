using Demo.Data;
using Demo.Features.Payments;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Payments;

/// <summary>Each restaurant's payments run on its own market's account (D10.1).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PaymentAccountTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(Market.US, "USD", "Payments:Stripe:US:SecretKey")]
    [InlineData(Market.AU, "AUD", "Payments:Stripe:AU:SecretKey")]
    public async Task A_restaurant_gets_its_markets_account_at_the_version_this_build_speaks(Market market, string currency, string keyName)
    {
        var tenant = new Tenant { Slug = "paid", Name = "Paid", Market = market, Currency = currency, TimeZone = "America/New_York" };
        await using (var platform = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi))
        await using (var scope = platform.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync(Ct);
        }

        await using var services = sql.CreateServices(TimeProvider.System);
        await using var tenantScope = services.CreateAsyncScope();
        tenantScope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenant.Id);
        var account = await tenantScope.ServiceProvider.GetRequiredService<DemoDbContext>().PaymentAccountOfAsync(tenant.Id, Ct);

        (account.Market, account.Currency, account.SecretKeyRef, account.Mode).ShouldBe((market, currency, keyName, PaymentMode.Test));
        account.ApiVersion.ShouldBe(Stripe.StripeConfiguration.ApiVersion);
    }

    [Fact]
    public void The_api_under_test_takes_no_real_payments() =>
        sql.Api.Services.GetRequiredService<IPaymentGateway>().Provider.ShouldBe(PaymentProviders.Test);

    [Fact]
    public void The_api_refuses_to_start_with_the_test_provider_outside_development_tests_and_demo_mode()
    {
        using var production = sql.Api.WithWebHostBuilder(builder => builder.UseSetting("environment", "Production"));

        Should.Throw<InvalidOperationException>(() => production.Services).Message.ShouldContain("Payments:Provider");
        sql.Api.Services.GetRequiredService<IConfiguration>()["Payments:Provider"].ShouldBe("Test");
    }
}
