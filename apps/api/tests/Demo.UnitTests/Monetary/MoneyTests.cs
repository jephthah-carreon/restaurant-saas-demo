using System.Text.Json;
using CsCheck;
using Demo.Platform.Json;
using Demo.Platform.Monetary;

namespace Demo.UnitTests.Monetary;

public sealed class MoneyTests
{
    private static readonly Gen<long> _minor = Gen.Long[-10_000_000, 10_000_000];

    private static readonly Gen<decimal[]> _weights = Gen.Int[0, 100_000].Select(cents => cents / 100m).Array[1, 30];

    // Prices without GST, whose decimals don't end.
    private static readonly Gen<decimal[]> _longWeights = Gen.Int[0, 100_000].Select(cents => cents / 100m / 1.1m).Array[1, 30];

    [Fact]
    public void Minor_units_and_the_amount_agree()
    {
        var money = Money.FromMinor(1250, "USD");

        money.Amount.ShouldBe(12.50m);
        money.Minor.ShouldBe(1250);
        money.ShouldBe(new Money(12.5m, "USD"));
    }

    [Theory]
    [InlineData("usd")]
    [InlineData("EUR")]
    [InlineData("")]
    public void An_unsupported_currency_is_refused(string currency) =>
        Should.Throw<ArgumentException>(() => new Money(1m, currency));

    [Fact]
    public void A_fraction_of_a_cent_is_refused() =>
        Should.Throw<ArgumentException>(() => new Money(0.165m, "USD"));

    [Theory]
    [InlineData("0.165", "0.17")]
    [InlineData("0.825", "0.83")]
    [InlineData("0.164", "0.16")]
    [InlineData("-0.165", "-0.17")]
    public void Rounding_goes_half_away_from_zero(string exact, string rounded) =>
        Money.Round(Parse(exact), "USD").Amount.ShouldBe(Parse(rounded));

    [Fact]
    public void Amounts_in_one_currency_add_and_subtract()
    {
        var price = new Money(9.99m, "AUD");

        (price + new Money(0.01m, "AUD")).ShouldBe(new Money(10m, "AUD"));
        (price - new Money(10m, "AUD")).ShouldBe(new Money(-0.01m, "AUD"));
        (price * 3).ShouldBe(new Money(29.97m, "AUD"));
    }

    [Fact]
    public void Mixing_currencies_throws()
    {
        var us = new Money(1m, "USD");
        var au = new Money(1m, "AUD");

        Should.Throw<InvalidOperationException>(() => us + au);
        Should.Throw<InvalidOperationException>(() => us - au);
    }

    [Fact]
    public void Leftover_cents_go_to_the_largest_remainders()
    {
        var shares = new Money(1m, "USD").Allocate([1m, 1m, 1m]);

        shares.Select(share => share.Minor).ShouldBe([34, 33, 33]);
        new Money(0.05m, "USD").Allocate([1m, 2m]).Select(share => share.Minor).ShouldBe([2, 3]);
        new Money(0.10m, "USD").Allocate([1m, 2m, 4m]).Select(share => share.Minor).ShouldBe([1, 3, 6]);
        new Money(-1m, "USD").Allocate([1m, 1m, 1m]).Select(share => share.Minor).ShouldBe([-34, -33, -33]);
    }

    [Fact]
    public void Nothing_can_be_shared_across_no_weight()
    {
        Money.Zero("USD").Allocate([0m, 0m]).ShouldBe([Money.Zero("USD"), Money.Zero("USD")]);
        Should.Throw<ArgumentException>(() => new Money(1m, "USD").Allocate([0m, 0m]));
        Should.Throw<ArgumentException>(() => new Money(1m, "USD").Allocate([]));
        Should.Throw<ArgumentException>(() => new Money(1m, "USD").Allocate([2m, -1m]));
    }

    [Fact]
    public void Shares_always_add_up_and_stay_within_a_cent_of_exact() =>
        Gen.Select(_minor, _weights).Where((_, weights) => weights.Sum() > 0).Sample((minor, weights) =>
        {
            var shares = Money.FromMinor(minor, "USD").Allocate(weights);
            var total = weights.Sum();

            return shares.Sum(share => share.Minor) == minor
                && shares.Zip(weights).All(pair => Math.Abs(pair.First.Minor - (minor * pair.Second / total)) < 1m)
                && shares.Zip(weights).All(pair => pair.Second > 0 || pair.First.Minor == 0);
        });

    [Fact]
    public void Shares_add_up_when_the_weights_have_endless_decimals()
    {
        Money.FromMinor(6143, "AUD").Allocate([39.77m / 1.1m]).ShouldBe([Money.FromMinor(6143, "AUD")]);
        Gen.Select(_minor, _longWeights).Where((_, weights) => weights.Sum() > 0).Sample((minor, weights) =>
            Money.FromMinor(minor, "AUD").Allocate(weights).Sum(share => share.Minor) == minor);
    }

    [Fact]
    public void Weights_of_any_size_can_share_an_amount() =>
        new Money(100_000m, "USD").Allocate([1e22m, 1e22m]).ShouldBe([new Money(50_000m, "USD"), new Money(50_000m, "USD")]);

    [Fact]
    public void Json_carries_minor_units_and_the_currency()
    {
        var json = JsonSerializer.Serialize(new Money(12.5m, "USD"), Options());

        json.ShouldBe("""{"amount":1250,"currency":"USD"}""");
        JsonSerializer.Deserialize<Money>(json, Options()).ShouldBe(new Money(12.5m, "USD"));
    }

    [Theory]
    [InlineData("""{"amount":1250,"currency":"EUR"}""")]
    [InlineData("""{"amount":1250,"currency":null}""")]
    [InlineData("""{"amount":12.5,"currency":"USD"}""")]
    [InlineData("""{"amount":1250}""")]
    [InlineData("""{"currency":"USD"}""")]
    public void Json_that_is_not_an_amount_is_refused(string json) =>
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<Money>(json, Options()));

    private static decimal Parse(string text) => decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    private static JsonSerializerOptions Options()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        JsonDefaults.Apply(options);
        return options;
    }
}
