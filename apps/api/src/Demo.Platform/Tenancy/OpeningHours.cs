namespace Demo.Platform.Tenancy;

/// <summary>What a store's weekly hours mean.</summary>
public static class OpeningHours
{
    private const int DayMinutes = 24 * 60;
    private const int WeekMinutes = 7 * DayMinutes;

    /// <summary>Whether the hours, on the clock of <paramref name="timeZone"/>, have the store open at <paramref name="utc"/>.</summary>
    public static bool IsOpenAt(IEnumerable<StoreOpeningPeriod> periods, string timeZone, DateTime utc)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone));
        return periods.Any(period => RunsFrom(period, today) || RunsFrom(period, today.AddDays(-1)));

        bool RunsFrom(StoreOpeningPeriod period, DateOnly date) =>
            period.Day == date.DayOfWeek
            && Opens(zone, period, date) <= utc
            && utc < Closes(zone, period, date);
    }

    /// <summary>When a store that is closed at <paramref name="utc"/> opens next; <see langword="null"/> when it is open or has no hours.</summary>
    public static DateTime? NextOpening(IReadOnlyList<StoreOpeningPeriod> periods, string timeZone, DateTime utc)
    {
        if (periods.Count == 0 || IsOpenAt(periods, timeZone, utc))
        {
            return null;
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone));
        // Two weeks, since a store's only hours of the week can be the ones the clock skips.
        return Enumerable.Range(0, 15)
            .Select(today.AddDays)
            .SelectMany(date => periods
                // One inside the hour the clock skips ends before it starts, so the store never opens for it.
                .Where(period => period.Day == date.DayOfWeek && Opens(zone, period, date) < Closes(zone, period, date))
                .Select(period => (DateTime?)Opens(zone, period, date)))
            .Where(opens => opens > utc)
            .Min();
    }

    /// <summary>The positions of the periods that start while another is still running, in order.</summary>
    public static IReadOnlyList<int> Overlapping(IReadOnlyList<StoreOpeningPeriod> periods)
    {
        var spans = periods
            .Select((period, index) =>
            {
                var start = ((int)period.Day * DayMinutes) + Minutes(period.OpensAt);
                var length = Minutes(period.ClosesAt) - Minutes(period.OpensAt);
                return (Index: index, Start: start, Length: length > 0 ? length : length + DayMinutes);
            })
            .ToList();

        // The week goes round, so a period also runs into one that starts earlier in it. Two that start together count once.
        return
        [
            .. spans
                .Where(span => spans.Any(other =>
                {
                    var into = (span.Start - other.Start + WeekMinutes) % WeekMinutes;
                    return other.Index != span.Index && into < other.Length && (into > 0 || other.Index < span.Index);
                }))
                .Select(span => span.Index),
        ];
    }

    private static DateTime Opens(TimeZoneInfo zone, StoreOpeningPeriod period, DateOnly date) => ToUtc(zone, date.ToDateTime(period.OpensAt));

    private static DateTime Closes(TimeZoneInfo zone, StoreOpeningPeriod period, DateOnly date) =>
        ToUtc(zone, date.AddDays(RunsPastMidnight(period) ? 1 : 0).ToDateTime(period.ClosesAt));

    /// <summary>A repeated time is its first pass, and a skipped one is as long after the jump as it is past it.</summary>
    private static DateTime ToUtc(TimeZoneInfo zone, DateTime local) =>
        DateTime.SpecifyKind(local - (zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local)), DateTimeKind.Utc);

    private static bool RunsPastMidnight(StoreOpeningPeriod period) => period.ClosesAt <= period.OpensAt;

    private static int Minutes(TimeOnly time) => (time.Hour * 60) + time.Minute;
}
