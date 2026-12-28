using System.ComponentModel;
using Demo.Api.Reports;
using Demo.Features.Performance;
using Microsoft.AspNetCore.Mvc;

namespace Demo.Api.Performance;

/// <summary>Which comparison to read.</summary>
public sealed record ComparisonQuery
{
    /// <summary>The report.</summary>
    [FromQuery(Name = "report"), Description("days, products or taxes. days when left out.")]
    public string? Report { get; init; }

    /// <summary>How far back.</summary>
    [FromQuery(Name = "years"), Description("1 or 3; 1 when left out.")]
    public int? Years { get; init; }
}

/// <summary>What to compare.</summary>
/// <param name="Report">days, products or taxes.</param>
/// <param name="Years">1 or 3, back from the last day with sales.</param>
public sealed record StartComparisonRequest(string Report, int Years);

/// <summary>What the figures are measured on.</summary>
/// <param name="Server">The database server, such as SQL Server 2025.</param>
/// <param name="Edition">Its edition.</param>
/// <param name="Orders">The orders in the database.</param>
/// <param name="SummariesBuiltAt">When the summaries were last brought up to date.</param>
public sealed record ComparedDatabaseResponse(string Server, string Edition, long Orders, DateTimeOffset? SummariesBuiltAt)
{
    internal static ComparedDatabaseResponse Of(ComparedDatabase database) =>
        new(database.Server, database.Edition, database.Orders, DashboardResponse.Utc(database.SummariesBuiltAtUtc));
}

/// <summary>A comparison: where it is, and the last result.</summary>
/// <param name="State">none until someone has run it.</param>
/// <param name="Step">The steps done of a running one.</param>
/// <param name="Steps">The steps it has.</param>
/// <param name="Measured">What the ways took that are done, while the others still run.</param>
/// <param name="Result">The last result. It stays while a new one is worked out, and after one that failed.</param>
/// <param name="KeptUntil">Until when starting it gives this again and runs nothing.</param>
public sealed record ComparisonResponse(
    ComparisonState State, int Step, int Steps, IReadOnlyList<WayResponse> Measured, ComparisonResultResponse? Result, DateTimeOffset? KeptUntil)
{
    internal static ComparisonResponse Of(ComparisonProgress? progress) => new(
        progress?.State ?? ComparisonState.None,
        progress?.Step ?? 0,
        ReportComparisons.Steps,
        [.. progress?.Measured.Select(WayResponse.Of) ?? []],
        progress?.Result is { } result ? ComparisonResultResponse.Of(result) : null,
        progress?.KeptUntil);
}

/// <summary>One report read in three ways.</summary>
/// <param name="From">The first trading day.</param>
/// <param name="To">The last trading day.</param>
/// <param name="MeasuredAt">When it was measured.</param>
/// <param name="Ways">From the orders without the columnstore indexes, from the orders with them, and from the summaries.</param>
/// <param name="Database">What it was measured on.</param>
public sealed record ComparisonResultResponse(DateOnly From, DateOnly To, DateTimeOffset MeasuredAt, IReadOnlyList<WayResponse> Ways, ComparedDatabaseResponse Database)
{
    internal static ComparisonResultResponse Of(ReportComparison comparison) => new(
        comparison.From,
        comparison.To,
        new(comparison.MeasuredAtUtc, TimeSpan.Zero),
        [.. comparison.Ways.Select(WayResponse.Of)],
        ComparedDatabaseResponse.Of(comparison.Database));
}

/// <summary>What one way took.</summary>
/// <param name="Way">Where the figures were read from.</param>
/// <param name="MedianMs">The time of the middle run, in milliseconds.</param>
/// <param name="RunsMs">The time of each run, after one to warm up.</param>
/// <param name="PagesRead">The 8 KB pages it read.</param>
/// <param name="RowsRead">The rows it read to work out the report.</param>
/// <param name="Rows">The rows of the report.</param>
/// <param name="RowsThatDiffer">How many of them aren't the same, to the cent, as those from the orders.</param>
public sealed record WayResponse(ReportWay Way, double MedianMs, IReadOnlyList<double> RunsMs, long PagesRead, long RowsRead, int Rows, int RowsThatDiffer)
{
    internal static WayResponse Of(WayFigures way) => new(way.Way, way.MedianMs, way.RunsMs, way.PagesRead, way.RowsRead, way.Rows, way.RowsThatDiffer);
}
