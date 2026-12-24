using Demo.Platform.Payments;

namespace Demo.UnitTests.Payments;

public sealed class StoreSurchargeTests
{
    private static readonly DateOnly _sunday = new(2026, 12, 27);
    private static readonly DateOnly _christmas = new(2026, 12, 25);

    [Theory]
    [InlineData(true, "2026-12-27", true)]
    [InlineData(true, "2026-12-26", false)]
    [InlineData(true, "2026-12-28", false)]
    [InlineData(true, "2026-12-25", true)]
    [InlineData(false, "2026-12-27", false)]
    [InlineData(false, "2026-12-25", true)]
    [InlineData(false, "2027-12-25", false)]
    public void It_applies_on_sundays_and_on_the_listed_dates(bool onSundays, string date, bool applies)
    {
        var settings = new StorePaymentSettings { SurchargeName = "Weekend rate", SurchargePercent = 10, SurchargeOnSundays = onSundays, SurchargeDates = [_christmas] };

        settings.SurchargeOn(DateOnly.ParseExact(date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))
            .ShouldBe(applies ? new StoreSurcharge("Weekend rate", 10) : null);
    }

    [Fact]
    public void A_store_without_one_never_has_it() =>
        new StorePaymentSettings { SurchargeOnSundays = true, SurchargePercent = 10 }.SurchargeOn(_sunday).ShouldBeNull();

    [Theory]
    [InlineData("10.00", "Sunday surcharge (10%)")]
    [InlineData("12.50", "Sunday surcharge (12.5%)")]
    [InlineData("2.25", "Sunday surcharge (2.25%)")]
    public void Its_line_says_the_percent(string percent, string name) =>
        new StoreSurcharge("Sunday surcharge", decimal.Parse(percent, System.Globalization.CultureInfo.InvariantCulture)).LineName.ShouldBe(name);
}
