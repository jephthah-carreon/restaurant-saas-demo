namespace Demo.Features.Reporting;

/// <summary>The periods a report can be asked for. Each runs on a store's own trading days (D12.2).</summary>
public enum ReportPeriod
{
    Today,
    Yesterday,

    /// <summary>Today and the six days before it.</summary>
    Last7Days,

    ThisMonth,
    LastMonth,

    /// <summary>This month so far and the eleven before it.</summary>
    Last12Months,

    /// <summary>Days somebody chose.</summary>
    Custom,
}

/// <summary>From one trading day to another, both included.</summary>
public readonly record struct DaySpan(DateOnly From, DateOnly To)
{
    public int Days => To.DayNumber - From.DayNumber + 1;
}

/// <summary>The trading days of a period, and those it can fairly be compared with (D12.2 (2)).</summary>
/// <param name="Span">The days.</param>
/// <param name="Before">The days to compare with; none for chosen days, which have no natural counterpart.</param>
/// <param name="EndsAtThisHour">
/// The last day isn't over, so the last day of <paramref name="Before"/> counts only up to the same hour.
/// </param>
public sealed record ReportDays(DaySpan Span, DaySpan? Before, bool EndsAtThisHour)
{
    /// <summary>The most days that can be chosen, so nobody asks for all the orders there ever were.</summary>
    public const int MaxChosenDays = 366;

    /// <param name="period">Any but <see cref="ReportPeriod.Custom"/>, whose days are chosen.</param>
    /// <param name="today">The store's trading day now.</param>
    public static ReportDays Of(ReportPeriod period, DateOnly today)
    {
        var month = new DateOnly(today.Year, today.Month, 1);
        return period switch
        {
            // The same weekday, since a Saturday says little about a Friday.
            ReportPeriod.Today => new(new(today, today), new DaySpan(today.AddDays(-7), today.AddDays(-7)), true),
            ReportPeriod.Yesterday => new(new(today.AddDays(-1), today.AddDays(-1)), new DaySpan(today.AddDays(-8), today.AddDays(-8)), false),
            ReportPeriod.Last7Days => new(new(today.AddDays(-6), today), new DaySpan(today.AddDays(-13), today.AddDays(-7)), true),
            // A shorter month before has no such day; then all of it counts.
            ReportPeriod.ThisMonth => new(new(month, today), new DaySpan(month.AddMonths(-1), today.AddMonths(-1)), today.AddMonths(-1).Day == today.Day),
            ReportPeriod.LastMonth => new(
                new(month.AddMonths(-1), month.AddDays(-1)), new DaySpan(month.AddMonths(-2), month.AddMonths(-1).AddDays(-1)), false),
            ReportPeriod.Last12Months => new(
                new(month.AddMonths(-11), today), new DaySpan(month.AddMonths(-23), today.AddYears(-1)), today.AddYears(-1).Day == today.Day),
            _ => throw new ArgumentOutOfRangeException(nameof(period), period, "Chosen days don't follow from today."),
        };
    }

    public static ReportDays Chosen(DateOnly from, DateOnly to) => new(new(from, to), null, false);
}

/// <summary>How long a step of the trend is.</summary>
public enum TrendStep
{
    Hour,
    Day,
    Month,
}

public static class TrendSteps
{
    /// <summary>The longest period shown by the day: two months.</summary>
    private const int MaxDays = 62;

    public static TrendStep For(DaySpan span) => span.Days switch
    {
        1 => TrendStep.Hour,
        <= MaxDays => TrendStep.Day,
        _ => TrendStep.Month,
    };
}
