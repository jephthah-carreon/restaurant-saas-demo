using Demo.Data.Reporting;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>Brings the summaries of the reports up to date with every order and refund that changed since the last run (D12.1 (4)).</summary>
public sealed partial class SalesSummariesJob(SalesSummaries summaries, ILogger<SalesSummariesJob> logger) : IJob
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var days = await summaries.RefreshAsync(cancellationToken);
        LogBuilt(logger, days);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Built the sales summaries of {Days} trading days again")]
    private static partial void LogBuilt(ILogger logger, int days);
}
