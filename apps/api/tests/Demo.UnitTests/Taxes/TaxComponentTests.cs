using Demo.Platform.Taxes;

namespace Demo.UnitTests.Taxes;

/// <summary>Which of a store's rates apply on a date.</summary>
public sealed class TaxComponentTests
{
    [Fact]
    public void The_latest_rate_that_has_started_replaces_the_one_before_it()
    {
        TaxComponent[] rates = [Rate("STATE", 0.05m, "2026-01-01"), Rate("STATE", 0.06m, "2026-06-01"), Rate("STATE", 0.07m, "2027-01-01")];

        RatesOn(rates, "2025-12-31").ShouldBeEmpty();
        RatesOn(rates, "2026-01-01").ShouldBe([0.05m]);
        RatesOn(rates, "2026-05-31").ShouldBe([0.05m]);
        RatesOn(rates, "2026-06-01").ShouldBe([0.06m]);
        RatesOn(rates, "2027-01-01").ShouldBe([0.07m]);
    }

    [Fact]
    public void A_rate_that_ended_does_not_bring_back_the_one_before_it()
    {
        TaxComponent[] rates = [Rate("CITY", 0.01m, "2026-01-01"), Rate("CITY", 0.02m, "2026-06-01", until: "2026-07-01")];

        RatesOn(rates, "2026-06-30").ShouldBe([0.02m]);
        RatesOn(rates, "2026-07-01").ShouldBeEmpty();
    }

    [Fact]
    public void Different_taxes_apply_together_in_their_own_order()
    {
        TaxComponent[] rates = [Rate("CITY", 0.01m, "2026-01-01", order: 1), Rate("STATE", 0.06m, "2026-01-01", order: 0)];

        TaxComponent.InForce(rates, new DateOnly(2026, 2, 1)).Select(rate => rate.Code).ShouldBe(["STATE", "CITY"]);
    }

    private static IEnumerable<decimal> RatesOn(TaxComponent[] rates, string date) =>
        TaxComponent.InForce(rates, Day(date)).Select(rate => rate.Rate);

    private static TaxComponent Rate(string code, decimal rate, string from, string? until = null, int order = 0) => new()
    {
        Code = code,
        Name = code,
        Rate = rate,
        AppliesTo = [TaxCategoryKind.PreparedFood],
        EffectiveFrom = Day(from),
        EffectiveUntil = until is null ? null : Day(until),
        SortOrder = order,
    };

    private static DateOnly Day(string date) => DateOnly.ParseExact(date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
