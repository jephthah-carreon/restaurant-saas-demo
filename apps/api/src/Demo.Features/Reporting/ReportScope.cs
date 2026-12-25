using Demo.Data;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Features.Reporting;

/// <summary>What a report is about: the stores and the period.</summary>
/// <param name="TenantId">The restaurant.</param>
/// <param name="Stores">Stores the reader may see; nothing here checks that.</param>
/// <param name="Period">The period, on each store's own trading days.</param>
/// <param name="Chosen">The days of <see cref="ReportPeriod.Custom"/>.</param>
public sealed record ReportRequest(Guid TenantId, IReadOnlyList<Guid> Stores, ReportPeriod Period, DaySpan? Chosen);

/// <summary>A store in a report, with the days the period is for it.</summary>
/// <param name="Id">The store.</param>
/// <param name="Name">Its name.</param>
/// <param name="Now">Its trading day and hour now.</param>
/// <param name="IsNextDate">Its calendar is already past the date of its trading day.</param>
/// <param name="StartsAt">The hour the first day starts at.</param>
/// <param name="LastBeforeStartsAt">The hour the last day to compare with starts at.</param>
/// <param name="Days">The days.</param>
/// <param name="ReadLive">All days are read from the orders (<see cref="ReportOptions.ReadLive"/>).</param>
public sealed record ReportStore(Guid Id, string Name, TradingDay Now, bool IsNextDate, int StartsAt, int LastBeforeStartsAt, ReportDays Days, bool ReadLive)
{
    /// <summary>
    /// The days that are read from the orders: today and yesterday, which the summaries may not have yet (D12.1 (5)).
    /// <see langword="null"/> when the period has neither.
    /// </summary>
    public DaySpan? Live => ReadLive ? Days.Span : Part(FirstLiveDay, DateOnly.MaxValue);

    /// <summary>The days that are read from the summaries, which are all the others.</summary>
    public DaySpan? Summed => ReadLive ? null : Part(DateOnly.MinValue, FirstLiveDay.AddDays(-1));

    private DateOnly FirstLiveDay => Now.BusinessDate.AddDays(-1);

    /// <summary>
    /// How many hours a day that starts at <paramref name="firstHour"/> is into now: -1 when it hasn't begun, 23 when all of
    /// it is over. It can be either while the store is in its trading day, around the day a new closeout hour starts.
    /// </summary>
    public int HoursInto(int firstHour) => IsNextDate
        ? Math.Min(Now.LocalHour + 24 - firstHour, 23)
        : Math.Max(Now.LocalHour - firstHour, -1);

    private DaySpan? Part(DateOnly first, DateOnly last)
    {
        var from = first > Days.Span.From ? first : Days.Span.From;
        var to = last < Days.Span.To ? last : Days.Span.To;
        return from <= to ? new(from, to) : null;
    }
}

public static class ReportStores
{
    /// <summary>The stores of the report by name, archived ones too: what they sold still counts.</summary>
    public static async Task<IReadOnlyList<ReportStore>> ReportStoresAsync(
        this DemoDbContext db, ReportRequest request, DateTime nowUtc, bool readLive, CancellationToken cancellationToken)
    {
        var stores = await db.Stores.IncludeArchived().AsNoTracking()
            .Where(store => request.Stores.Contains(store.Id))
            .OrderBy(store => store.Name).ThenBy(store => store.Id)
            .ToListAsync(cancellationToken);
        return [.. stores.Select(store =>
        {
            var now = store.TradingDayAt(nowUtc);
            var days = request.Chosen is { } chosen ? ReportDays.Chosen(chosen.From, chosen.To) : ReportDays.Of(request.Period, now.BusinessDate);
            return new ReportStore(
                store.Id,
                store.Name,
                now,
                store.DateAt(nowUtc) > now.BusinessDate,
                store.TradingDayStartsAt(days.Span.From),
                store.TradingDayStartsAt(days.Before?.To ?? days.Span.To),
                days,
                readLive);
        })];
    }
}
