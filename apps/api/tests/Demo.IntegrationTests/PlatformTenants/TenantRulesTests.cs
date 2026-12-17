using Demo.Api.PlatformTenants;
using Demo.Platform.Tenancy;

namespace Demo.IntegrationTests.PlatformTenants;

public sealed class TenantRulesTests
{
    [Theory]
    [InlineData("abc")]
    [InlineData("harbor-grill")]
    [InlineData("cafe-2")]
    [InlineData("demo-1")]
    [InlineData("demo-100")]
    public void Accepts_a_slug_within_the_rules(string slug) => TenantRules.SlugProblems(slug).ShouldBeEmpty();

    [Fact]
    public void Accepts_the_longest_slug() => TenantRules.SlugProblems(new string('a', 63)).ShouldBeEmpty();

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("Harbor")]
    [InlineData("harbor grill")]
    [InlineData("café")]
    [InlineData("harbor_grill")]
    [InlineData("-harbor")]
    [InlineData("harbor-")]
    [InlineData("xn--caf-dma")]
    [InlineData("admin")]
    [InlineData("api")]
    [InlineData("www")]
    [InlineData("mail")]
    [InlineData("media")]
    [InlineData("support")]
    [InlineData("demo-01")]
    [InlineData("demo-20")]
    [InlineData("demo-99")]
    public void Refuses_a_slug_outside_the_rules(string slug) => TenantRules.SlugProblems(slug).ShouldNotBeEmpty();

    [Fact]
    public void Refuses_a_slug_one_character_too_long() => TenantRules.SlugProblems(new string('a', 64)).ShouldNotBeEmpty();

    [Theory]
    [InlineData(Market.US, "USD", true)]
    [InlineData(Market.US, "AUD", false)]
    [InlineData(Market.AU, "AUD", true)]
    [InlineData(Market.AU, "NZD", true)]
    [InlineData(Market.AU, "USD", false)]
    public void A_market_takes_only_its_own_currencies(Market market, string currency, bool allowed) =>
        TenantRules.CurrenciesFor(market).Contains(currency).ShouldBe(allowed);

    [Theory]
    [InlineData("America/New_York", true)]
    [InlineData("Australia/Sydney", true)]
    [InlineData("Pacific/Auckland", true)]
    [InlineData("UTC", true)]
    [InlineData("Eastern Standard Time", false)]
    [InlineData("Mars/Olympus_Mons", false)]
    [InlineData("", false)]
    public void Knows_an_IANA_time_zone(string id, bool known) => TenantRules.IsTimeZone(id).ShouldBe(known);
}
