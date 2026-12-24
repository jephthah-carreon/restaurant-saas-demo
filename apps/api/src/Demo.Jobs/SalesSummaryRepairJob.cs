using Demo.Data.Reporting;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>Builds the last days of every store's summaries again, whether they changed or not, in case a change was missed (D12.1 (4)).</summary>
public sealed partial class SalesSummaryRepairJob(SalesSummaries summaries, TimeProvider timeProvider, ILogger<SalesSummaryRepairJob> logger) : IJob
{
    public const int DaysBack = 7;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var from = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime).AddDays(-DaysBack);
        var days = await summaries.RepairAsync(from, cancellationToken);
        LogBuilt(logger, days);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Checked the sales summaries by building {Days} trading days again")]
    private static partial void LogBuilt(ILogger logger, int days);
}
