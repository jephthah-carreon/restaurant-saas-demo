using System.Globalization;
using Demo.Platform.Tenancy;

namespace Demo.UnitTests.Tenancy;

/// <summary>Weekly hours with split shifts and closing after midnight.</summary>
public sealed class OpeningHoursTests
{
    private static readonly StoreOpeningPeriod[] _week =
    [
        Period(DayOfWeek.Tuesday, "11:30", "14:30"),
        Period(DayOfWeek.Tuesday, "17:00", "22:00"),
        Period(DayOfWeek.Saturday, "18:00", "02:00"),
        Period(DayOfWeek.Sunday, "00:00", "00:00"),
    ];

    // 22 December 2026 is a Tuesday.
    [Theory]
    [InlineData("2026-12-22T11:29:59", false)]
    [InlineData("2026-12-22T11:30:00", true)]
    [InlineData("2026-12-22T14:30:00", false)]
    [InlineData("2026-12-22T17:00:00", true)]
    [InlineData("2026-12-22T22:00:00", false)]
    [InlineData("2026-12-23T12:00:00", false)]
    [InlineData("2026-12-26T17:59:00", false)]
    [InlineData("2026-12-26T23:59:59", true)]
    [InlineData("2026-12-27T01:59:59", true)]
    [InlineData("2026-12-27T23:59:59", true)]
    [InlineData("2026-12-28T00:00:00", false)]
    public void A_store_is_open_inside_its_hours(string local, bool open) =>
        IsOpen(_week, local).ShouldBe(open);

    [Fact]
    public void Hours_past_midnight_end_the_next_morning()
    {
        StoreOpeningPeriod[] saturday = [Period(DayOfWeek.Saturday, "18:00", "02:00")];

        IsOpen(saturday, "2026-12-27T01:59:00").ShouldBeTrue();
        IsOpen(saturday, "2026-12-27T02:00:00").ShouldBeFalse();
        IsOpen(saturday, "2026-12-26T01:00:00").ShouldBeFalse();
    }

    [Fact]
    public void A_store_without_hours_is_closed() => IsOpen([], "2026-12-22T12:00:00").ShouldBeFalse();

    // Chicago's clock goes from 2:00 back to 1:00 on 1 November 2026, and Sydney's from 3:00 back to 2:00 on 5 April 2026.
    [Theory]
    [InlineData("America/Chicago", "01:30", "2026-11-01T06:29:00Z", true)]
    [InlineData("America/Chicago", "01:30", "2026-11-01T06:30:00Z", false)]
    [InlineData("America/Chicago", "01:30", "2026-11-01T07:15:00Z", false)]
    [InlineData("America/Chicago", "02:00", "2026-11-01T07:59:00Z", true)]
    [InlineData("America/Chicago", "02:00", "2026-11-01T08:00:00Z", false)]
    [InlineData("Australia/Sydney", "02:30", "2026-04-04T15:29:00Z", true)]
    [InlineData("Australia/Sydney", "02:30", "2026-04-04T16:15:00Z", false)]
    public void A_store_that_closed_in_a_repeated_hour_stays_closed(string zone, string closes, string at, bool open) =>
        OpeningHours.IsOpenAt([Period(DayOfWeek.Saturday, "18:00", closes)], zone, Utc(at)).ShouldBe(open);

    // Chicago's clock goes from 2:00 to 3:00 on 8 March 2026.
    [Theory]
    [InlineData("2026-03-08T07:59:00Z", true)]
    [InlineData("2026-03-08T08:00:00Z", false)]
    public void A_store_that_closes_at_a_skipped_hour_closes_when_the_clock_jumps(string at, bool open) =>
        OpeningHours.IsOpenAt([Period(DayOfWeek.Saturday, "18:00", "02:00")], "America/Chicago", Utc(at)).ShouldBe(open);

    [Theory]
    [InlineData("2026-12-22T09:00:00", "2026-12-22T11:30:00")]
    [InlineData("2026-12-22T11:30:00", null)]
    [InlineData("2026-12-22T15:00:00", "2026-12-22T17:00:00")]
    [InlineData("2026-12-22T22:00:00", "2026-12-26T18:00:00")]
    [InlineData("2026-12-28T00:00:00", "2026-12-29T11:30:00")]
    public void A_closed_store_opens_at_its_next_start(string local, string? opens) =>
        OpeningHours.NextOpening(_week, "UTC", Utc(local + "Z")).ShouldBe(opens is null ? null : Utc(opens + "Z"));

    [Fact]
    public void A_store_open_once_a_week_opens_again_a_week_later()
    {
        StoreOpeningPeriod[] monday = [Period(DayOfWeek.Monday, "09:00", "10:00")];

        OpeningHours.NextOpening(monday, "UTC", Utc("2026-12-21T12:00:00Z")).ShouldBe(Utc("2026-12-28T09:00:00Z"));
        OpeningHours.NextOpening([], "UTC", Utc("2026-12-21T12:00:00Z")).ShouldBeNull();
    }

    // Chicago's clock goes from 2:00 to 3:00 on 8 March 2026.
    [Fact]
    public void The_next_opening_follows_a_clock_change_and_is_marked_as_utc()
    {
        var opens = OpeningHours.NextOpening([Period(DayOfWeek.Sunday, "09:00", "17:00")], "America/Chicago", Utc("2026-03-08T07:00:00Z"));

        opens.ShouldBe(Utc("2026-03-08T14:00:00Z"));
        opens!.Value.Kind.ShouldBe(DateTimeKind.Utc);
    }

    [Fact]
    public void Hours_that_start_in_the_skipped_hour_start_as_long_after_it()
    {
        StoreOpeningPeriod[] night = [Period(DayOfWeek.Sunday, "02:15", "05:00")];

        OpeningHours.NextOpening(night, "America/Chicago", Utc("2026-03-08T07:00:00Z")).ShouldBe(Utc("2026-03-08T08:15:00Z"));
        OpeningHours.IsOpenAt(night, "America/Chicago", Utc("2026-03-08T08:14:00Z")).ShouldBeFalse();
        OpeningHours.IsOpenAt(night, "America/Chicago", Utc("2026-03-08T08:15:00Z")).ShouldBeTrue();
    }

    [Fact]
    public void Hours_the_clock_skips_are_never_announced()
    {
        StoreOpeningPeriod[] skipped = [Period(DayOfWeek.Sunday, "02:15", "03:00")];

        OpeningHours.NextOpening([.. skipped, Period(DayOfWeek.Monday, "09:00", "17:00")], "America/Chicago", Utc("2026-03-08T07:00:00Z"))
            .ShouldBe(Utc("2026-03-09T14:00:00Z"));
        OpeningHours.NextOpening(skipped, "America/Chicago", Utc("2026-03-08T07:00:00Z")).ShouldBe(Utc("2026-03-15T07:15:00Z"));
        OpeningHours.NextOpening(skipped, "America/Chicago", Utc("2026-03-07T18:00:00Z")).ShouldBe(Utc("2026-03-15T07:15:00Z"));
    }

    [Fact]
    public void Hours_that_only_touch_do_not_overlap() => OpeningHours.Overlapping(
    [
        Period(DayOfWeek.Monday, "09:00", "12:00"),
        Period(DayOfWeek.Monday, "12:00", "00:00"),
        Period(DayOfWeek.Tuesday, "00:00", "02:00"),
    ]).ShouldBeEmpty();

    [Fact]
    public void The_later_of_two_overlapping_periods_is_named()
    {
        OpeningHours.Overlapping([Period(DayOfWeek.Monday, "13:00", "15:00"), Period(DayOfWeek.Monday, "09:00", "13:30")]).ShouldBe([0]);
        OpeningHours.Overlapping([Period(DayOfWeek.Monday, "18:00", "02:00"), Period(DayOfWeek.Tuesday, "01:00", "03:00")]).ShouldBe([1]);
        OpeningHours.Overlapping(
            [Period(DayOfWeek.Monday, "08:00", "20:00"), Period(DayOfWeek.Monday, "09:00", "10:00"), Period(DayOfWeek.Monday, "12:00", "13:00")]).ShouldBe([1, 2]);
    }

    [Fact]
    public void Saturday_night_runs_into_sunday_morning()
    {
        OpeningHours.Overlapping([Period(DayOfWeek.Sunday, "01:00", "09:00"), Period(DayOfWeek.Saturday, "18:00", "02:00")]).ShouldBe([0]);
        OpeningHours.Overlapping([Period(DayOfWeek.Sunday, "02:00", "09:00"), Period(DayOfWeek.Saturday, "18:00", "02:00")]).ShouldBeEmpty();
    }

    private static bool IsOpen(StoreOpeningPeriod[] week, string local) => OpeningHours.IsOpenAt(week, "UTC", Utc(local + "Z"));

    private static DateTime Utc(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);

    private static StoreOpeningPeriod Period(DayOfWeek day, string opens, string closes) => new()
    {
        Day = day,
        OpensAt = TimeOnly.Parse(opens, CultureInfo.InvariantCulture),
        ClosesAt = TimeOnly.Parse(closes, CultureInfo.InvariantCulture),
    };
}
