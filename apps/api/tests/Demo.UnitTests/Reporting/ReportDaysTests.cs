using System.Globalization;
using Demo.Features.Reporting;

namespace Demo.UnitTests.Reporting;

public sealed class ReportDaysTests
{
    [Theory]
    [InlineData(ReportPeriod.Today, "2026-12-25", "2026-12-25..2026-12-25", "2026-12-18..2026-12-18", true)]
    [InlineData(ReportPeriod.Yesterday, "2026-12-25", "2026-12-24..2026-12-24", "2026-12-17..2026-12-17", false)]
    [InlineData(ReportPeriod.Last7Days, "2026-12-25", "2026-12-19..2026-12-25", "2026-12-12..2026-12-18", true)]
    [InlineData(ReportPeriod.ThisMonth, "2026-12-25", "2026-12-01..2026-12-25", "2026-11-01..2026-11-25", true)]
    [InlineData(ReportPeriod.ThisMonth, "2027-01-01", "2027-01-01..2027-01-01", "2026-12-01..2026-12-01", true)]
    [InlineData(ReportPeriod.ThisMonth, "2027-03-30", "2027-03-01..2027-03-30", "2027-02-01..2027-02-28", false)]
    [InlineData(ReportPeriod.LastMonth, "2027-03-30", "2027-02-01..2027-02-28", "2027-01-01..2027-01-31", false)]
    [InlineData(ReportPeriod.LastMonth, "2027-01-15", "2026-12-01..2026-12-31", "2026-11-01..2026-11-30", false)]
    [InlineData(ReportPeriod.Last12Months, "2026-12-25", "2026-01-01..2026-12-25", "2025-01-01..2025-12-25", true)]
    [InlineData(ReportPeriod.Last12Months, "2028-02-29", "2027-03-01..2028-02-29", "2026-03-01..2027-02-28", false)]
    public void A_period_is_compared_with_the_same_days_before(ReportPeriod period, string today, string span, string before, bool endsAtThisHour)
    {
        var days = ReportDays.Of(period, DateOnly.Parse(today, CultureInfo.InvariantCulture));

        Text(days.Span).ShouldBe(span);
        Text(days.Before.ShouldNotBeNull()).ShouldBe(before);
        days.EndsAtThisHour.ShouldBe(endsAtThisHour);
    }

    [Fact]
    public void Chosen_days_are_compared_with_nothing() =>
        ReportDays.Chosen(new(2026, 12, 1), new(2026, 12, 3)).ShouldBe(new(new(new(2026, 12, 1), new(2026, 12, 3)), null, false));

    [Theory]
    [InlineData(1, TrendStep.Hour)]
    [InlineData(2, TrendStep.Day)]
    [InlineData(62, TrendStep.Day)]
    [InlineData(63, TrendStep.Month)]
    public void The_steps_of_a_trend_follow_its_length(int days, TrendStep step)
    {
        var from = new DateOnly(2026, 1, 1);

        TrendSteps.For(new(from, from.AddDays(days - 1))).ShouldBe(step);
    }

    private static string Text(DaySpan span) => $"{span.From:O}..{span.To:O}";
}
