using System.ComponentModel;
using System.Text.Json;
using Demo.Api.Access;
using Demo.Data;
using Demo.Features.Reporting;
using Demo.Platform.Access;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Reports;

/// <summary>The period and the stores of a report.</summary>
public record ReportQuery
{
    /// <summary>The period, on each store's own trading days.</summary>
    [FromQuery(Name = "period"), Description("today, yesterday, last7Days, thisMonth, lastMonth, last12Months or custom, on each store's own trading days. today when left out.")]
    public string? Period { get; init; }

    /// <summary>The first trading day of a custom period.</summary>
    [FromQuery(Name = "from"), Description("The first trading day of a custom period.")]
    public DateOnly? From { get; init; }

    /// <summary>The last trading day of a custom period.</summary>
    [FromQuery(Name = "to"), Description("The last trading day of a custom period, itself included. Up to 366 days.")]
    public DateOnly? To { get; init; }

    /// <summary>Only these stores.</summary>
    [FromQuery(Name = "stores"), Description("The ids of the stores, separated by commas. All of your stores when left out.")]
    public string? Stores { get; init; }
}

/// <summary>What a query comes to: a request, or what is wrong with it.</summary>
/// <param name="Request">The request; <see langword="null"/> when a store isn't one of the member's, or with errors.</param>
/// <param name="Errors">What is wrong with each field.</param>
internal sealed record ReadReportQuery(ReportRequest? Request, Dictionary<string, string[]> Errors)
{
    /// <summary>Long enough for the ids of every store a plan allows.</summary>
    private const int MaxStoresLength = 4000;

    public static async Task<ReadReportQuery> ReadAsync(
        ReportQuery query, DemoDbContext db, MemberAccess? member, Guid tenantId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var period = Value(query.Period, "period", ReportPeriod.Today, errors);
        var chosen = Chosen(query, period, DateOnly.FromDateTime(now.UtcDateTime), errors);
        var asked = Ids(query.Stores, errors);
        if (errors.Count > 0)
        {
            return new(null, errors);
        }

        var mine = await db.StoresOf(member).IncludeArchived().Select(store => store.Id).ToListAsync(cancellationToken);
        if (asked.Except(mine).Any())
        {
            return new(null, errors);
        }

        return new(new(tenantId, asked.Count == 0 ? mine : asked, period, chosen), errors);
    }

    /// <summary>The value with this name in JSON.</summary>
    public static TEnum Value<TEnum>(string? name, string field, TEnum otherwise, Dictionary<string, string[]> errors)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrEmpty(name))
        {
            return otherwise;
        }

        var names = Enum.GetValues<TEnum>().ToDictionary(value => JsonNamingPolicy.CamelCase.ConvertName(value.ToString()), StringComparer.Ordinal);
        if (names.TryGetValue(name, out var value))
        {
            return value;
        }

        errors[field] = [$"Use one of {string.Join(", ", names.Keys)}."];
        return otherwise;
    }

    private static DaySpan? Chosen(ReportQuery query, ReportPeriod period, DateOnly today, Dictionary<string, string[]> errors)
    {
        if (period != ReportPeriod.Custom)
        {
            if ((query.From ?? query.To) is not null)
            {
                errors[query.From is null ? "to" : "from"] = ["Days go with the custom period only."];
            }

            return null;
        }

        if (query.From is null)
        {
            errors["from"] = ["Choose the first day."];
        }

        if (query.To is null)
        {
            errors["to"] = ["Choose the last day."];
        }

        if (query is not { From: { } first, To: { } last })
        {
            return null;
        }

        if (last < first)
        {
            errors["to"] = ["The last day can't be before the first."];
        }
        else if (new DaySpan(first, last).Days > ReportDays.MaxChosenDays)
        {
            errors["to"] = [$"Choose up to {ReportDays.MaxChosenDays} days."];
        }

        else if (last > today.AddDays(1))
        {
            // Where the day begins first, it is already tomorrow by UTC.
            errors["to"] = ["That day hasn't come yet."];
        }

        return new(first, last);
    }

    private static List<Guid> Ids(string? list, Dictionary<string, string[]> errors)
    {
        List<Guid> ids = [];
        var isTooLong = list?.Length > MaxStoresLength;
        foreach (var part in isTooLong ? [] : (list ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Guid.TryParse(part, out var id))
            {
                ids.Add(id);
            }
            else
            {
                errors["stores"] = ["Send store ids, separated by commas."];
            }
        }

        if (isTooLong)
        {
            errors["stores"] = ["That's too many stores. Leave it out for all of yours."];
        }

        return [.. ids.Distinct().Order()];
    }
}
