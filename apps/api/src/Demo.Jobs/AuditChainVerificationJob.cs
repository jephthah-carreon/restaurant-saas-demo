using Demo.Data.Audit;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>
/// Checks every audit chain each night (D5.3). A break is logged as critical and fails the run, so it shows as an
/// error in the job's trace as well as the logs.
/// </summary>
public sealed partial class AuditChainVerificationJob(AuditChainVerifier verifier, ILogger<AuditChainVerificationJob> logger) : IJob
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var breaks = await verifier.VerifyAllAsync(cancellationToken);
        foreach (var found in breaks)
        {
            LogBreak(logger, found.TenantId, found.Seq, found.Problem);
        }

        if (breaks.Count > 0)
        {
            throw new AuditChainBrokenException(breaks);
        }

        LogVerified(logger);
    }

    [LoggerMessage(Level = LogLevel.Critical, Message = "Audit chain of tenant {TenantId} (empty: the platform) is broken at entry {Seq}: {Problem}")]
    private static partial void LogBreak(ILogger logger, Guid? tenantId, long seq, string problem);

    [LoggerMessage(Level = LogLevel.Information, Message = "Every audit chain verified")]
    private static partial void LogVerified(ILogger logger);
}

/// <summary>At least one audit chain is broken.</summary>
public sealed class AuditChainBrokenException(IReadOnlyList<AuditChainBreak> breaks)
    : JobFoundProblemException($"{breaks.Count} audit chain(s) broken.")
{
    public IReadOnlyList<AuditChainBreak> Breaks { get; } = breaks;
}
