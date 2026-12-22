using System.Globalization;
using CsCheck;
using Demo.Platform.Tenancy;

namespace Demo.UnitTests.Tenancy;

/// <summary>Which trading day a moment belongs to (D12.1), across daylight-saving changes and changes to the closeout hour.</summary>
public sealed class TradingDayTests
{
    private const string Chicago = "America/Chicago";
    private const string Sydney = "Australia/Sydney";

    [Theory]
    [InlineData("2026-12-23T03:00:00Z", "2026-12-22", 21)]
    [InlineData("2026-12-23T09:59:59Z", "2026-12-22", 3)]
    [InlineData("2026-12-23T10:00:00Z", "2026-12-23", 4)]
    [InlineData("2027-01-01T08:30:00Z", "2026-12-31", 2)]
    public void A_sale_after_midnight_belongs_to_the_day_before_until_closeout(string at, string day, int hour) =>
        Store(Chicago).TradingDayAt(Utc(at)).ShouldBe(new TradingDay(Date(day), hour));

    // Chicago: 2:00 becomes 3:00 on 8 March 2026, and 2:00 becomes 1:00 on 1 November 2026.
    // Sydney: 3:00 becomes 2:00 on 5 April 2026, and 2:00 becomes 3:00 on 4 October 2026.
    [Theory]
    [InlineData(Chicago, 4, "2026-03-08T08:59:59Z", "2026-03-07", 3)]
    [InlineData(Chicago, 4, "2026-03-08T09:00:00Z", "2026-03-08", 4)]
    [InlineData(Chicago, 2, "2026-03-08T07:59:59Z", "2026-03-07", 1)]
    [InlineData(Chicago, 2, "2026-03-08T08:00:00Z", "2026-03-08", 3)]
    [InlineData(Chicago, 4, "2026-11-01T06:30:00Z", "2026-10-31", 1)]
    [InlineData(Chicago, 4, "2026-11-01T07:30:00Z", "2026-10-31", 1)]
    [InlineData(Chicago, 4, "2026-11-01T09:59:59Z", "2026-10-31", 3)]
    [InlineData(Chicago, 4, "2026-11-01T10:00:00Z", "2026-11-01", 4)]
    [InlineData(Sydney, 4, "2026-04-04T17:59:59Z", "2026-04-04", 3)]
    [InlineData(Sydney, 4, "2026-04-04T18:00:00Z", "2026-04-05", 4)]
    [InlineData(Sydney, 3, "2026-04-04T15:30:00Z", "2026-04-04", 2)]
    [InlineData(Sydney, 3, "2026-04-04T16:30:00Z", "2026-04-04", 2)]
    [InlineData(Sydney, 3, "2026-04-04T17:00:00Z", "2026-04-05", 3)]
    [InlineData(Sydney, 4, "2026-10-03T16:59:59Z", "2026-10-03", 3)]
    [InlineData(Sydney, 4, "2026-10-03T17:00:00Z", "2026-10-04", 4)]
    public void Daylight_saving_moves_no_sale_to_the_wrong_day(string zone, int closeout, string at, string day, int hour) =>
        Store(zone, closeout).TradingDayAt(Utc(at)).ShouldBe(new TradingDay(Date(day), hour));

    [Fact]
    public void A_later_closeout_hour_applies_from_the_next_trading_day()
    {
        var store = Store(Chicago);

        store.SetTradingDay(Chicago, 6, Utc("2026-12-22T18:00:00Z"));

        Days(store, "2026-12-23T09:59:00Z", "2026-12-23T10:00:00Z", "2026-12-23T11:30:00Z", "2026-12-24T11:30:00Z", "2026-12-24T12:00:00Z")
            .ShouldBe(["2026-12-22", "2026-12-23", "2026-12-23", "2026-12-23", "2026-12-24"]);
    }

    [Fact]
    public void An_earlier_closeout_hour_applies_from_the_next_trading_day()
    {
        var store = Store(Chicago);

        store.SetTradingDay(Chicago, 1, Utc("2026-12-22T18:00:00Z"));

        Days(store, "2026-12-23T08:00:00Z", "2026-12-23T10:00:00Z", "2026-12-24T06:59:00Z", "2026-12-24T07:00:00Z")
            .ShouldBe(["2026-12-22", "2026-12-23", "2026-12-23", "2026-12-24"]);
    }

    [Fact]
    public void A_new_time_zone_applies_from_the_next_trading_day()
    {
        var store = Store(Chicago);

        store.SetTradingDay("America/New_York", 4, Utc("2026-12-22T18:00:00Z"));

        store.TradingDayAt(Utc("2026-12-23T09:30:00Z")).ShouldBe(new TradingDay(Date("2026-12-22"), 3));
        store.TradingDayAt(Utc("2026-12-23T10:00:00Z")).ShouldBe(new TradingDay(Date("2026-12-23"), 5));
        store.TradingDayAt(Utc("2026-12-24T09:00:00Z")).ShouldBe(new TradingDay(Date("2026-12-24"), 4));
    }

    [Fact]
    public void Changing_it_again_before_it_applies_keeps_the_hour_in_force_today()
    {
        var store = Store(Chicago);
        store.SetTradingDay(Chicago, 6, Utc("2026-12-22T18:00:00Z"));

        store.SetTradingDay(Chicago, 2, Utc("2026-12-22T19:00:00Z"));

        store.CloseoutChangeAt(Utc("2026-12-22T19:00:00Z")).ShouldBe(new CloseoutChange(4, Date("2026-12-23")));
        Days(store, "2026-12-23T09:00:00Z", "2026-12-23T10:00:00Z", "2026-12-24T08:00:00Z")
            .ShouldBe(["2026-12-22", "2026-12-23", "2026-12-24"]);
    }

    [Fact]
    public void Nothing_is_pending_once_a_change_applies_or_is_taken_back()
    {
        var store = Store(Chicago);
        store.CloseoutChangeAt(Utc("2026-12-22T18:00:00Z")).ShouldBeNull();

        store.SetTradingDay(Chicago, 6, Utc("2026-12-22T18:00:00Z"));
        store.CloseoutChangeAt(Utc("2026-12-22T18:00:00Z")).ShouldBe(new CloseoutChange(4, Date("2026-12-23")));
        store.CloseoutChangeAt(Utc("2026-12-23T10:00:00Z")).ShouldBeNull();

        store.SetTradingDay(Chicago, 4, Utc("2026-12-22T18:05:00Z"));
        store.CloseoutChangeAt(Utc("2026-12-22T18:05:00Z")).ShouldBeNull();
    }

    [Fact]
    public void The_trading_day_never_goes_back_whatever_changes()
    {
        var zone = Gen.Int[0, 4].Select(index => new[] { Chicago, Sydney, "America/New_York", "Pacific/Auckland", "Pacific/Honolulu" }[index]);
        var step = Gen.Select(Gen.Int[1, 60 * 30], Gen.Bool, zone, Gen.Int[0, Platform.Tenancy.Store.MaxCloseoutHour]);

        Gen.Select(Gen.Int[0, 365 * 24 * 60], step.Array[1, 40]).Sample((start, steps) =>
        {
            var store = Store(Chicago);
            var now = Utc("2026-01-01T00:00:00Z").AddMinutes(start);
            var last = store.TradingDayAt(now).BusinessDate;
            foreach (var (minutes, change, timeZone, closeout) in steps)
            {
                now = now.AddMinutes(minutes);
                var before = store.TradingDayAt(now);
                if (change)
                {
                    store.SetTradingDay(timeZone, closeout, now);
                }

                var after = store.TradingDayAt(now);
                if (after != before || after.BusinessDate < last)
                {
                    return false;
                }

                last = after.BusinessDate;
            }

            return true;
        });
    }

    private static Store Store(string zone, int closeout = Platform.Tenancy.Store.DefaultCloseoutHour) =>
        new() { Slug = "store", Name = "Store", TimeZone = zone, TaxMarket = Market.US, CloseoutHour = closeout };

    private static string[] Days(Store store, params string[] instants) =>
        [.. instants.Select(at => store.TradingDayAt(Utc(at)).BusinessDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))];

    private static DateTime Utc(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);

    private static DateOnly Date(string text) => DateOnly.Parse(text, CultureInfo.InvariantCulture);
}
