using Demo.Platform.Taxes;
using static Demo.Platform.Taxes.TaxCategoryKind;

namespace Demo.UnitTests.Taxes;

/// <summary>How a store's rates change from a date on, with past dates keeping theirs.</summary>
public sealed class TaxScheduleTests
{
    private static readonly DateOnly _today = new(2026, 12, 23);

    private static readonly Guid _store = Guid.NewGuid();

    private readonly List<TaxComponent> _rates = [];

    [Fact]
    public void A_new_rate_starts_on_its_date_and_leaves_the_one_before_it()
    {
        Use(TaxPresets.Austin);

        Set("TX_SALES", 0.09m, _today.AddDays(10)).ShouldBeTrue();

        On(_today.AddDays(9)).ShouldBe(["TX_SALES 0.0825"]);
        On(_today.AddDays(10)).ShouldBe(["TX_SALES 0.09"]);
        var added = _rates.MaxBy(rate => rate.EffectiveFrom)!;
        (added.Name, added.SourceUrl, added.CheckedOn).ShouldBe(("Texas sales tax", null, null));
    }

    [Fact]
    public void A_rate_set_again_for_the_same_date_is_corrected_in_place()
    {
        Use(TaxPresets.Austin);
        Set("TX_SALES", 0.09m, _today);

        Set("TX_SALES", 0.0875m, _today).ShouldBeTrue();

        _rates.Count.ShouldBe(2);
        On(_today).ShouldBe(["TX_SALES 0.0875"]);
    }

    [Fact]
    public void A_change_of_what_is_taxed_keeps_where_the_rate_came_from()
    {
        Use(TaxPresets.Austin);

        TaxSchedule.SetRate(_rates, "TX_SALES", 0.0825m, [Surcharge, PreparedFood], _today).ShouldBeTrue();

        var added = _rates.MaxBy(rate => rate.EffectiveFrom)!;
        added.AppliesTo.ShouldBe([PreparedFood, Surcharge]);
        added.SourceUrl.ShouldNotBeNull();
        added.CheckedOn.ShouldBe(TaxPresets.CheckedOn);
    }

    [Fact]
    public void Setting_what_already_applies_changes_nothing()
    {
        Use(TaxPresets.Austin);

        Set("TX_SALES", 0.0825m, _today).ShouldBeFalse();

        _rates.Count.ShouldBe(1);
    }

    [Fact]
    public void A_preset_applies_from_today_and_past_dates_keep_their_rates()
    {
        Use(TaxPresets.Chicago);
        Set("IL_SALES", 0.2m, _today.AddDays(30));

        TaxSchedule.Apply(_rates, TaxPresets.Austin, _store, _today).ShouldBeTrue();

        On(_today.AddDays(-1)).ShouldBe(["IL_SALES 0.1050", "CHI_RESTAURANT 0.005", "MPEA_FOOD 0.01", "CHI_SOFT_DRINK 0.03"]);
        On(_today).ShouldBe(["TX_SALES 0.0825"]);
        On(_today.AddDays(60)).ShouldBe(["TX_SALES 0.0825"]);
        _rates.ShouldAllBe(rate => rate.EffectiveUntil == null || rate.EffectiveUntil > rate.EffectiveFrom);
    }

    [Fact]
    public void Applying_the_preset_again_undoes_changes_and_only_those()
    {
        Use(TaxPresets.Chicago);
        var before = _rates.ToList();
        Set("IL_SALES", 0.2m, _today);
        Set("MPEA_FOOD", 0.02m, _today.AddDays(5));

        TaxSchedule.Apply(_rates, TaxPresets.Chicago, _store, _today).ShouldBeTrue();
        TaxSchedule.Apply(_rates, TaxPresets.Chicago, _store, _today).ShouldBeFalse();

        _rates.ShouldBe(before, ignoreOrder: true);
    }

    [Fact]
    public void Applying_the_preset_brings_back_the_source_of_a_rate_typed_in_by_hand()
    {
        Use(TaxPresets.Austin);
        Set("TX_SALES", 0.09m, _today);
        Set("TX_SALES", 0.0825m, _today);

        TaxSchedule.Apply(_rates, TaxPresets.Austin, _store, _today).ShouldBeTrue();

        TaxComponent.InForce(_rates, _today).ShouldHaveSingleItem().CheckedOn.ShouldNotBeNull();
    }

    [Fact]
    public void A_preset_brings_back_a_tax_that_had_ended()
    {
        Use(TaxPresets.Chicago);
        TaxSchedule.Apply(_rates, TaxPresets.Austin, _store, _today.AddDays(-7));

        TaxSchedule.Apply(_rates, TaxPresets.Chicago, _store, _today);

        On(_today.AddDays(-1)).ShouldBe(["TX_SALES 0.0825"]);
        On(_today).ShouldBe(["IL_SALES 0.1050", "CHI_RESTAURANT 0.005", "MPEA_FOOD 0.01", "CHI_SOFT_DRINK 0.03"]);
    }

    [Fact]
    public void A_store_without_taxes_gets_the_preset_with_its_past_rates()
    {
        TaxSchedule.Apply(_rates, TaxPresets.Chicago, _store, _today).ShouldBeTrue();

        On(new(2026, 7, 31)).ShouldContain("IL_SALES 0.1025");
        On(_today).ShouldContain("IL_SALES 0.1050");
    }

    private void Use(TaxPreset preset) => _rates.AddRange(preset.ComponentsFor(_store));

    private bool Set(string code, decimal rate, DateOnly from) =>
        TaxSchedule.SetRate(_rates, code, rate, _rates.First(row => row.Code == code).AppliesTo, from);

    private IEnumerable<string> On(DateOnly date) =>
        TaxComponent.InForce(_rates, date).Select(rate => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{rate.Code} {rate.Rate}"));
}
