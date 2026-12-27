using Demo.Data;
using Demo.Data.Menus;
using Demo.Platform.Audit;
using Demo.Platform.Media;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>
/// Deletes every tenant's photos that no item has shown for a week, with their files (D19.3). The row goes in the same
/// transaction, so a file that can't be deleted is tried again on the next run.
/// </summary>
public sealed partial class UnusedImagesJob(
    DemoDbContext db, IServiceScopeFactory scopes, AuditContextHolder audit, IBlobStore blobs, TimeProvider timeProvider, ILogger<UnusedImagesJob> logger) : IJob
{
    public const int BatchSize = 100;

    public static readonly TimeSpan Kept = TimeSpan.FromDays(7);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (audit.Current is not AuditContext actor)
        {
            throw new InvalidOperationException("The job's scope doesn't say who acts.");
        }

        var cutoff = timeProvider.GetUtcNow().UtcDateTime - Kept;
        var deleted = 0;
        List<Guid> failed = [];
        var failures = new ItemFailures("Deleting unused images");
        while (await DueAsync(cutoff, failed, cancellationToken) is { Count: > 0 } due)
        {
            foreach (var (id, tenantId) in due)
            {
                try
                {
                    await DeleteAsync(id, tenantId, cutoff, actor, cancellationToken);
                    deleted++;
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    failed.Add(id);
                    failures.Add(exception);
                    LogFailed(logger, exception, id);
                }
            }
        }

        LogDeleted(logger, deleted);
        failures.ThrowIfAny();
    }

    private async Task<List<(Guid Id, Guid TenantId)>> DueAsync(DateTime cutoff, List<Guid> failed, CancellationToken cancellationToken)
    {
        var due = await db.MenuImages
            .IgnoreTenantFilter()
            .Where(image => image.UnusedSinceUtc < cutoff && !failed.Contains(image.Id))
            .OrderBy(image => image.UnusedSinceUtc).ThenBy(image => image.Id)
            .Select(image => new { image.Id, image.TenantId })
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        return [.. due.Select(image => (image.Id, image.TenantId))];
    }

    private async Task DeleteAsync(Guid id, Guid tenantId, DateTime cutoff, AuditContext actor, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(actor);
        var tenantDb = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        await using var transaction = await tenantDb.Database.BeginTransactionAsync(cancellationToken);
        await tenantDb.LockUntilCommitAsync(TenantMenus.LockName(tenantId), cancellationToken);
        if (await tenantDb.MenuImages.AsTracking().SingleOrDefaultAsync(row => row.Id == id && row.UnusedSinceUtc < cutoff, cancellationToken) is not { } image)
        {
            return;
        }

        tenantDb.MenuImages.Remove(image);
        await tenantDb.SaveChangesAsync(cancellationToken);
        foreach (var key in image.Keys())
        {
            await blobs.DeleteAsync(key, cancellationToken);
        }

        await transaction.CommitAsync(CancellationToken.None);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} unused images")]
    private static partial void LogDeleted(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unused image {Id} couldn't be deleted; it will be tried again")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid id);
}
