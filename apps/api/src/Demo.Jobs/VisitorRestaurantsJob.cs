using System.Linq.Expressions;
using Demo.Data;
using Demo.Data.Audit;
using Demo.Data.Reporting;
using Demo.Platform.Audit;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>
/// Clears away the restaurants whose visitors are done with them (D21.1 (4)): a day old, unused for two hours, or deleted
/// by the visitor. Everything goes, the restaurant's audit chain too, and its place is free. The platform's own chain
/// keeps how long the deleted one was and what it ended with.
/// </summary>
public sealed partial class VisitorRestaurantsJob(
    DemoDbContext db, IServiceScopeFactory scopes, AuditContextHolder audit, TimeProvider timeProvider, ILogger<VisitorRestaurantsJob> logger) : IJob
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (audit.Current is not AuditContext actor)
        {
            throw new InvalidOperationException("The job's scope doesn't say who acts.");
        }

        var due = await Due(db).Select(place => place.TenantId).ToListAsync(cancellationToken);
        var failures = new ItemFailures("Clearing visitors' restaurants");
        foreach (var tenantId in due)
        {
            try
            {
                await ClearAsync(tenantId, actor, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                LogFailed(logger, exception, tenantId);
                failures.Add(exception);
            }
        }

        failures.ThrowIfAny();
    }

    private async Task ClearAsync(Guid tenantId, AuditContext actor, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(actor);
        var scoped = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        await using var transaction = await scoped.Database.BeginTransactionAsync(cancellationToken);
        await scoped.LockUntilCommitAsync(DemoSlot.LockName, cancellationToken);
        // Its visitor may have come back since the list was read.
        if (await Due(scoped).SingleOrDefaultAsync(place => place.TenantId == tenantId, cancellationToken) is not { } place)
        {
            return;
        }

        // Its summaries may be being built.
        await scoped.LockUntilCommitAsync(SalesSummaries.LockName(tenantId), cancellationToken);
        // A save under way would add its audit entry after the others were deleted.
        await scoped.LockAuditChainUntilCommitAsync(tenantId, cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var chain = scoped.AuditLog.Where(entry => entry.TenantId == tenantId);
        var auditEntries = await chain.LongCountAsync(cancellationToken);
        var lastHash = await chain.OrderByDescending(entry => entry.Seq).Select(entry => entry.Hash).FirstOrDefaultAsync(cancellationToken);
        var why = place.IsDeleted ? "deleted" : place.ClaimedAtUtc <= now - DemoSlot.Lifetime ? "day over" : "unused";
        await scope.ServiceProvider.GetRequiredService<BulkAudit>().ExecuteSqlAsync(
            $"EXEC ops.DeleteVisitorRestaurant {tenantId}, {now}",
            new AuditIntent("tenant.purged", nameof(Tenant), tenantId.ToString("D"), Details: new
            {
                place.Slug,
                Why = why,
                AuditEntries = auditEntries,
                LastAuditHash = lastHash is null ? null : Convert.ToHexString(lastHash),
            }),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        LogCleared(logger, place.Slug, why);
    }

    private IQueryable<Place> Due(DemoDbContext context)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var (madeBy, usedBy) = (now - DemoSlot.Lifetime, now - DemoSlot.IdleLifetime);
        Expression<Func<Place, bool>> isDue = place =>
            place.IsDeleted || place.ClaimedAtUtc <= madeBy || (place.LastUsedAtUtc ?? place.ClaimedAtUtc) <= usedBy;
        return context.DemoSlots
            .Join(
                context.Tenants,
                slot => slot.TenantId,
                tenant => tenant.Id,
                (slot, tenant) => new Place
                {
                    TenantId = tenant.Id,
                    Slug = slot.Slug,
                    ClaimedAtUtc = slot.ClaimedAtUtc,
                    LastUsedAtUtc = slot.LastUsedAtUtc,
                    IsDeleted = tenant.Status == TenantStatus.Deleted,
                })
            .Where(isDue);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cleared the visitor's restaurant at {Slug}: {Why}")]
    private static partial void LogCleared(ILogger logger, string slug, string why);

    [LoggerMessage(Level = LogLevel.Error, Message = "The visitor's restaurant {TenantId} couldn't be cleared, so it keeps its place until the next run")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid tenantId);

    private sealed record Place
    {
        public required Guid TenantId { get; init; }

        public required string Slug { get; init; }

        public required DateTime? ClaimedAtUtc { get; init; }

        public required DateTime? LastUsedAtUtc { get; init; }

        public required bool IsDeleted { get; init; }
    }
}
