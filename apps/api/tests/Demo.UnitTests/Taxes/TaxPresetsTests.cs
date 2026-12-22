using Demo.Platform.Taxes;

namespace Demo.UnitTests.Taxes;

/// <summary>The rates a store can start from, as checked at the start of M3 (R3's addendum).</summary>
public sealed class TaxPresetsTests
{
    private static readonly DateOnly _today = new(2026, 12, 23);

    [Theory]
    [InlineData("chicago", TaxCategoryKind.PreparedFood, 0.12)]
    [InlineData("chicago", TaxCategoryKind.SoftDrink, 0.15)]
    [InlineData("chicago", TaxCategoryKind.Surcharge, 0.12)]
    [InlineData("chicago", TaxCategoryKind.DeliveryFee, 0)]
    [InlineData("austin", TaxCategoryKind.PreparedFood, 0.0825)]
    [InlineData("austin", TaxCategoryKind.SoftDrink, 0.0825)]
    [InlineData("austin", TaxCategoryKind.Surcharge, 0.0825)]
    [InlineData("austin", TaxCategoryKind.DeliveryFee, 0.0825)]
    [InlineData("sydney", TaxCategoryKind.PreparedFood, 0.10)]
    [InlineData("sydney", TaxCategoryKind.SoftDrink, 0.10)]
    [InlineData("sydney", TaxCategoryKind.Surcharge, 0.10)]
    [InlineData("sydney", TaxCategoryKind.DeliveryFee, 0.10)]
    [InlineData("new-zealand", TaxCategoryKind.PreparedFood, 0.15)]
    [InlineData("new-zealand", TaxCategoryKind.DeliveryFee, 0.15)]
    public void Each_kind_of_sale_bears_the_checked_total(string preset, TaxCategoryKind kind, decimal total) =>
        TotalOn(preset, kind, _today).ShouldBe(total);

    [Fact]
    public void Nothing_taxes_what_is_not_taxable() =>
        TaxPresets.All.ShouldAllBe(preset => TotalOn(preset.Key, TaxCategoryKind.NonTaxable, _today) == 0);

    [Theory]
    [InlineData("2026-07-31", 0.1175)]
    [InlineData("2026-08-01", 0.12)]
    public void Chicago_keeps_the_rate_from_before_the_August_2026_rise(string date, decimal total) =>
        TotalOn("chicago", TaxCategoryKind.PreparedFood, DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(total);

    [Fact]
    public void Every_rate_says_where_it_comes_from_and_when_that_was_checked()
    {
        foreach (var rate in TaxPresets.All.SelectMany(preset => preset.ComponentsFor(Guid.NewGuid())))
        {
            new Uri(rate.SourceUrl!).Scheme.ShouldBe("https", rate.Code);
            rate.SourceUrl!.Length.ShouldBeLessThanOrEqualTo(TaxComponent.MaxSourceUrlLength);
            rate.CheckedOn.ShouldBe(new DateOnly(2026, 12, 23), rate.Code);
            rate.Code.Length.ShouldBeInRange(1, TaxComponent.MaxCodeLength);
            rate.Name.Length.ShouldBeInRange(1, TaxComponent.MaxNameLength);
        }
    }

    [Theory]
    [InlineData("chicago", null, "Receipt")]
    [InlineData("austin", null, "Receipt")]
    [InlineData("sydney", "ABN", "Tax invoice")]
    [InlineData("new-zealand", "GST number", "Tax invoice")]
    public void Receipts_say_what_the_place_expects(string preset, string? taxIdLabel, string title)
    {
        var profile = TaxPresets.All.Single(row => row.Key == preset).ProfileFor(Guid.NewGuid());

        (profile.TaxIdLabel, profile.ReceiptTitle).ShouldBe((taxIdLabel, title));
    }

    [Fact]
    public void Keys_are_unique() => TaxPresets.All.Select(preset => preset.Key).ShouldBeUnique();

    private static decimal TotalOn(string preset, TaxCategoryKind kind, DateOnly date) =>
        TaxComponent.InForce(TaxPresets.All.Single(row => row.Key == preset).ComponentsFor(Guid.NewGuid()), date)
            .Where(component => component.AppliesTo.Contains(kind))
            .Sum(component => component.Rate);
}
