namespace Demo.Features.Performance;

/// <summary>A report that can be read in three ways.</summary>
public enum ComparedReport
{
    Days,
    Products,
    Taxes,
}

/// <summary>Where a report's figures are read from.</summary>
public enum ReportWay
{
    /// <summary>The orders, without the columnstore indexes.</summary>
    Orders,

    /// <summary>The orders, where SQL Server may choose the columnstore indexes.</summary>
    Columnstore,

    /// <summary>The summaries, as the reports themselves do for all but the last days.</summary>
    Summaries,
}

/// <summary>Which report to compare, over how many years.</summary>
public sealed record ComparisonRequest(ComparedReport Report, int Years)
{
    /// <summary>Over a few days reading the orders is fast enough, so there is nothing to compare.</summary>
    public static IReadOnlyList<int> Periods { get; } = [1, 3];
}

/// <summary>What one way took.</summary>
/// <param name="Way">The way.</param>
/// <param name="RunsMs">The time of each run, in the order they ran.</param>
/// <param name="PagesRead">The 8 KB pages the median run read.</param>
/// <param name="RowsRead">The rows it read to work out the report.</param>
/// <param name="Rows">The rows of the report.</param>
/// <param name="RowsThatDiffer">How many of them aren't the same, to the cent, as those from the orders.</param>
public sealed record WayFigures(ReportWay Way, IReadOnlyList<double> RunsMs, long PagesRead, long RowsRead, int Rows, int RowsThatDiffer)
{
    public double MedianMs { get; } = RunsMs.Order().ElementAt(RunsMs.Count / 2);
}

/// <summary>What the figures were measured on.</summary>
/// <param name="Server">Such as SQL Server 2025.</param>
/// <param name="Edition">Such as Express Edition.</param>
/// <param name="Orders">The orders in the database.</param>
/// <param name="SummariesBuiltAtUtc">When the summaries were last brought up to date.</param>
public sealed record ComparedDatabase(string Server, string Edition, long Orders, DateTime? SummariesBuiltAtUtc);

/// <summary>One report read in three ways (D13.1).</summary>
public sealed record ReportComparison(
    ComparisonRequest Request, DateOnly From, DateOnly To, DateTime MeasuredAtUtc, IReadOnlyList<WayFigures> Ways, ComparedDatabase Database);
