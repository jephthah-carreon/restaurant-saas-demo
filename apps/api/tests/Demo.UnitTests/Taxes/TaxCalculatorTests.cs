using CsCheck;
using Demo.Features.Taxes;
using Demo.Platform.Monetary;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using static Demo.Platform.Taxes.TaxCategoryKind;

namespace Demo.UnitTests.Taxes;

/// <summary>R3's test cases, and that every cent of tax belongs to a line.</summary>
public sealed class TaxCalculatorTests
{
    private static readonly DateOnly _today = new(2026, 12, 23);

    [Fact]
    public void Chicago_adds_each_of_its_taxes()
    {
        var result = Calculate(TaxPresets.Chicago, (10.00m, PreparedFood));

        result.Taxes.Select(tax => (tax.Code, tax.Taxable.Amount, tax.Tax.Amount)).ShouldBe(
            [("IL_SALES", 10.00m, 1.05m), ("CHI_RESTAURANT", 10.00m, 0.05m), ("MPEA_FOOD", 10.00m, 0.10m), ("CHI_SOFT_DRINK", 0m, 0m)]);
        result.Tax.Amount.ShouldBe(1.20m);
        result.Total.Amount.ShouldBe(11.20m);
    }

    [Fact]
    public void A_canned_drink_in_Chicago_also_bears_the_soft_drink_tax() =>
        Calculate(TaxPresets.Chicago, (10.00m, SoftDrink)).Tax.Amount.ShouldBe(1.50m);

    [Theory]
    [InlineData(10.00, 0.83)]
    [InlineData(2.00, 0.17)] // 0.165: banker's rounding would give 0.16.
    public void Austin_rounds_half_a_cent_up(decimal price, decimal tax) =>
        Calculate(TaxPresets.Austin, (price, PreparedFood)).Tax.Amount.ShouldBe(tax);

    [Fact]
    public void Sydney_and_New_Zealand_prices_already_hold_the_tax()
    {
        var sydney = Calculate(TaxPresets.Sydney, (11.00m, PreparedFood));
        (sydney.Tax.Amount, sydney.Net.Amount, sydney.Total.Amount).ShouldBe((1.00m, 10.00m, 11.00m));

        var newZealand = Calculate(TaxPresets.NewZealand, (23.00m, PreparedFood));
        (newZealand.Tax.Amount, newZealand.Net.Amount, newZealand.Total.Amount).ShouldBe((3.00m, 20.00m, 23.00m));
    }

    [Fact]
    public void Several_taxes_inside_a_price_are_taken_out_of_the_same_net_amount()
    {
        TaxComponent[] rates = [Rate("A", 0.10m), Rate("B", 0.05m)];

        var result = TaxCalculator.Calculate(new(true, "AUD", rates, [new(Aud(11.50m), PreparedFood)]));

        result.Taxes.Select(tax => tax.Tax.Amount).ShouldBe([1.00m, 0.50m]);
        result.Net.Amount.ShouldBe(10.00m);
    }

    [Fact]
    public void Only_the_taxes_of_a_line_share_its_price()
    {
        TaxComponent[] rates = [Rate("FOOD", 0.10m), Rate("DRINK", 0.05m, SoftDrink)];

        var result = TaxCalculator.Calculate(new(true, "AUD", rates, [new(Aud(11.00m), PreparedFood)]));

        result.Taxes.Select(tax => tax.Tax.Amount).ShouldBe([1.00m, 0m]);
    }

    [Theory]
    [InlineData(PreparedFood, PreparedFood)]
    [InlineData(DeliveryFee, Surcharge)]
    public void Half_a_cent_inside_the_prices_of_several_lines_still_rounds_up(TaxCategoryKind second, TaxCategoryKind third)
    {
        // 4% inside A$0.13 is exactly half a cent, but its share of each line never ends.
        TaxableLine[] lines = [new(Aud(0.04m), PreparedFood), new(Aud(0.04m), second), new(Aud(0.05m), third)];

        TaxCalculator.Calculate(new(true, "AUD", [Rate("A", 0.04m, PreparedFood, DeliveryFee, Surcharge)], lines)).Tax.Amount.ShouldBe(0.01m);
    }

    [Fact]
    public void Tax_is_rounded_for_the_order_and_shared_between_its_lines()
    {
        // 0.0825 a line would round to 0.08 each, 0.24 in all.
        var result = Calculate(TaxPresets.Austin, (1.00m, PreparedFood), (1.00m, PreparedFood), (1.00m, PreparedFood));

        result.Tax.Amount.ShouldBe(0.25m);
        result.Taxes.Single().ByLine.Select(share => share.Tax.Amount).ShouldBe([0.09m, 0.08m, 0.08m]);
    }

    [Fact]
    public void Only_taxable_lines_bear_tax()
    {
        var result = Calculate(TaxPresets.Austin, (10.00m, PreparedFood), (5.00m, NonTaxable));

        result.Tax.Amount.ShouldBe(0.83m);
        result.Taxes.Single().ByLine.Select(share => share.Tax.Amount).ShouldBe([0.83m, 0m]);
    }

    [Fact]
    public void A_delivery_fee_is_taxed_in_Austin_and_not_in_Chicago()
    {
        Calculate(TaxPresets.Austin, (4.00m, DeliveryFee)).Tax.Amount.ShouldBe(0.33m);
        Calculate(TaxPresets.Chicago, (4.00m, DeliveryFee)).Tax.Amount.ShouldBe(0m);
    }

    [Fact]
    public void A_surcharge_is_taxed_like_the_food() =>
        Calculate(TaxPresets.Chicago, (10.00m, Surcharge)).Tax.Amount.ShouldBe(1.20m);

    [Theory]
    [InlineData("2026-07-31", 11.75)]
    [InlineData("2026-08-01", 12.00)]
    public void Chicago_charges_the_rate_of_the_day(string date, decimal tax)
    {
        var day = DateOnly.ParseExact(date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        Calculate(TaxPresets.Chicago, day, (100.00m, PreparedFood)).Tax.Amount.ShouldBe(tax);
    }

    [Fact]
    public void An_order_without_lines_or_taxes_owes_nothing()
    {
        Calculate(TaxPresets.Chicago).Total.Amount.ShouldBe(0m);
        TaxCalculator.Calculate(new(false, "USD", [], [new(new Money(5.00m, "USD"), PreparedFood)])).Total.Amount.ShouldBe(5.00m);
    }

    [Fact]
    public void A_line_below_zero_or_in_another_currency_is_refused()
    {
        Should.Throw<ArgumentException>(() => Calculate(TaxPresets.Austin, (-1.00m, PreparedFood)));
        Should.Throw<ArgumentException>(() => TaxCalculator.Calculate(new(false, "USD", [], [new(Aud(1.00m), PreparedFood)])));
    }

    [Fact]
    public void Every_cent_of_tax_belongs_to_a_line_and_the_amounts_add_up()
    {
        var line = Gen.Select(Gen.Long[0, 50_000], Gen.Enum<TaxCategoryKind>());
        Gen.Select(Gen.Int[0, TaxPresets.All.Count - 1].Select(index => TaxPresets.All[index]), line.List[0, 12]).Sample((preset, lines) =>
        {
            var result = Calculate(preset, [.. lines.Select(row => (row.Item1 / 100m, row.Item2))]);

            foreach (var tax in result.Taxes)
            {
                tax.ByLine.Count.ShouldBe(lines.Count);
                tax.ByLine.Sum(share => share.Tax.Minor).ShouldBe(tax.Tax.Minor);
                tax.ByLine.ShouldAllBe(share => share.Tax.Minor >= 0);
            }

            result.Taxes.Sum(tax => tax.Tax.Minor).ShouldBe(result.Tax.Minor);
            (result.Net + result.Tax).ShouldBe(result.Total);
            result.Net.Minor.ShouldBeGreaterThanOrEqualTo(0);
            var prices = lines.Sum(row => row.Item1);
            (result.PricesIncludeTax ? result.Total : result.Net).Minor.ShouldBe(prices);
        });
    }

    private static TaxResult Calculate(TaxPreset preset, params (decimal Price, TaxCategoryKind Kind)[] lines) => Calculate(preset, _today, lines);

    private static TaxResult Calculate(TaxPreset preset, DateOnly date, params (decimal Price, TaxCategoryKind Kind)[] lines) =>
        TaxCalculator.Calculate(new(
            preset.Market.PricesIncludeTax(),
            preset.Currency,
            TaxComponent.InForce(preset.ComponentsFor(Guid.NewGuid()), date),
            [.. lines.Select(line => new TaxableLine(new Money(line.Price, preset.Currency), line.Kind))]));

    private static Money Aud(decimal amount) => new(amount, "AUD");

    private static TaxComponent Rate(string code, decimal rate, params TaxCategoryKind[] kinds) => new()
    {
        Code = code,
        Name = code,
        Rate = rate,
        AppliesTo = kinds is [] ? [PreparedFood] : kinds,
        EffectiveFrom = new(2026, 1, 1),
    };
}
