using Demo.Data;
using Demo.Data.Payments;
using Demo.Platform.Audit;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>
/// Sends every tenant's refunds that the payment provider hasn't confirmed: those it didn't answer for, and payments that
/// paid for nothing (D10.4 (4)). The same refund sent again does its work once, for as long as the provider remembers it.
/// </summary>
public sealed partial class RefundsJob(
    DemoDbContext db, IServiceScopeFactory scopes, AuditContextHolder audit, IPaymentGateway gateway, TimeProvider timeProvider, ILogger<RefundsJob> logger) : IJob
{
    /// <summary>Long enough for the request that made it to send it first.</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromMinutes(1);

    /// <summary>A provider remembers a refund for 24 hours. Sent after that, the money could go back twice.</summary>
    public static readonly TimeSpan SafeToRepeat = TimeSpan.FromHours(23);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (audit.Current is not AuditContext actor)
        {
            throw new InvalidOperationException("The job's scope doesn't say who acts.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var (oldest, newest) = (now - SafeToRepeat, now - Wait);
        var waiting = await db.Set<Refund>().IgnoreTenantFilter()
            .Where(refund => refund.Status == RefundStatus.Pending && refund.ProviderRefundId == null && refund.CreatedAtUtc <= newest)
            .OrderBy(refund => refund.CreatedAtUtc)
            .Select(refund => new { refund.Id, refund.TenantId, IsSafe = refund.SentAtUtc == null || refund.SentAtUtc > oldest })
            .ToListAsync(cancellationToken);
        var failures = new ItemFailures("Sending refunds");
        foreach (var refund in waiting.Where(refund => refund.IsSafe))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<TenantContext>().Use(refund.TenantId);
                scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(actor);
                await scope.ServiceProvider.GetRequiredService<RefundSettling>().SendAsync(gateway, refund.Id, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                LogFailed(logger, exception, refund.Id);
                failures.Add(exception);
            }
        }

        var old = waiting.FindAll(refund => !refund.IsSafe);
        if (old.Count > 0)
        {
            LogTooOld(logger, old.Count, old[0].Id);
        }

        failures.ThrowIfAny();
        if (old.Count > 0)
        {
            throw new JobFoundProblemException($"{old.Count} refunds got no answer for a day and have to be looked up at the provider, {old[0].Id} first.");
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Refund {RefundId} couldn't be sent, so the next run tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid refundId);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Count} refunds got no answer for a day and aren't sent again: look at the provider whether they were made, {RefundId} first")]
    private static partial void LogTooOld(ILogger logger, int count, Guid refundId);
}
