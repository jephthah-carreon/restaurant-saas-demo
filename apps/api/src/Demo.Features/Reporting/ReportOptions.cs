namespace Demo.Features.Reporting;

/// <summary>Settings from the <c>Reports</c> section.</summary>
public sealed class ReportOptions
{
    public const string SectionName = "Reports";

    /// <summary>Reads every day from the orders, as if there were no summaries. Only for measuring what they save (docs/benchmarks.md).</summary>
    public bool ReadLive { get; set; }
}
