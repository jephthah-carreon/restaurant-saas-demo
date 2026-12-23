using Demo.Features.Ordering;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;

namespace Demo.UnitTests.Ordering;

/// <summary>The times a customer can choose for a scheduled pickup (D1.12): today, while open, after the kitchen's time.</summary>
public sealed class PickupTimesTests
{
    private static readonly DateTime _noonInChicago = Utc(2026, 12, 23, 18, 0);

    [Fact]
    public void Times_start_after_the_prep_time_on_the_slot_and_end_at_closing()
    {
        var times = PickupTimes.Of(Store(), Settings(prep: 20, slot: 15), Daily(new(9, 0), new(13, 0)), _noonInChicago.AddMinutes(3));

        times.ShouldBe([Utc(2026, 12, 23, 18, 30), Utc(2026, 12, 23, 18, 45)]);
    }

    [Fact]
    public void A_time_right_at_the_end_of_the_prep_time_is_offered()
    {
        PickupTimes.Of(Store(), Settings(prep: 30, slot: 30), Daily(new(9, 0), new(13, 0)), _noonInChicago)
            .ShouldBe([Utc(2026, 12, 23, 18, 30)]);
    }

    [Fact]
    public void A_break_in_the_day_has_no_times()
    {
        StoreOpeningPeriod[] hours = [.. Daily(new(9, 0), new(13, 0)), .. Daily(new(17, 0), new(18, 0))];

        PickupTimes.Of(Store(), Settings(prep: 5, slot: 30), hours, _noonInChicago)
            .ShouldBe([Utc(2026, 12, 23, 18, 30), Utc(2026, 12, 23, 23, 0), Utc(2026, 12, 23, 23, 30)]);
    }

    [Fact]
    public void Times_run_past_midnight_until_the_trading_day_ends()
    {
        var times = PickupTimes.Of(Store(closeout: 4), Settings(prep: 5, slot: 60), Daily(new(0, 0), new(0, 0)), Utc(2026, 12, 24, 5, 0));

        times.ShouldBe([.. Enumerable.Range(6, 4).Select(hour => Utc(2026, 12, 24, hour, 0))]);
    }

    [Fact]
    public void Times_follow_the_stores_clock_when_its_offset_has_half_an_hour()
    {
        // 12:10 in Adelaide, at +10:30.
        var times = PickupTimes.Of(Store("Australia/Adelaide"), Settings(prep: 5, slot: 60), Daily(new(9, 0), new(15, 0)), Utc(2026, 12, 23, 1, 40));

        times.ShouldBe([Utc(2026, 12, 23, 2, 30), Utc(2026, 12, 23, 3, 30)]);
    }

    [Fact]
    public void A_store_without_scheduled_pickup_offers_none()
    {
        var settings = Settings(prep: 5, slot: 60);
        settings.WebScheduledPickup = false;

        PickupTimes.Of(Store(), settings, Daily(new(0, 0), new(0, 0)), _noonInChicago).ShouldBeEmpty();
    }

    private static DateTime Utc(int year, int month, int day, int hour, int minute) => new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static Store Store(string timeZone = "America/Chicago", int closeout = 4)
    {
        var store = new Store { Slug = "s", Name = "S", TimeZone = timeZone, TaxMarket = Market.US };
        store.CloseoutHour = closeout;
        return store;
    }

    private static StoreOrderingSettings Settings(int prep, int slot) => new() { PrepMinutes = prep, SlotMinutes = slot };

    private static StoreOpeningPeriod[] Daily(TimeOnly opens, TimeOnly closes) =>
        [.. Enum.GetValues<DayOfWeek>().Select(day => new StoreOpeningPeriod { Day = day, OpensAt = opens, ClosesAt = closes })];
}
