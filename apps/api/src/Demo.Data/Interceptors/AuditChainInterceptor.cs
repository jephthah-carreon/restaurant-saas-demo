using System.Data;
using System.Data.Common;
using Demo.Data.Audit;
using Demo.Platform.Audit;
using Demo.Platform.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace Demo.Data.Interceptors;

/// <summary>
/// Links each new audit entry into its chain (one per tenant, one for the platform) as it is saved. Appends to a chain
/// are serialised with a transaction-owned application lock, so the chain has no gaps or forks however many requests
/// write at once; when the caller has no transaction, the interceptor opens one around the save. Registered after the
/// audit interceptor, so it sees every entry that save adds.
/// </summary>
public sealed class AuditChainInterceptor(ISigningKeyProvider keys) : SaveChangesInterceptor
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(15);

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is DemoDbContext db && NewEntries(db) is { Count: > 0 } entries)
        {
            EnsureNoOwnedTransaction(db);
            db.AuditTransaction = db.Database.CurrentTransaction is null ? db.Database.BeginTransaction() : null;
            try
            {
                foreach (var chain in InLockOrder(entries))
                {
                    Lock(db, chain.Key);
                    var last = db.AuditLog.AsNoTracking().Where(entry => entry.TenantId == chain.Key)
                        .OrderByDescending(entry => entry.Seq).Select(entry => new ChainHead(entry.Seq, entry.Hash)).FirstOrDefault();
                    Link(chain, last);
                }
            }
            catch
            {
                EndOwned(db, commit: false);
                AuditInterceptor.Forget(db);
                throw;
            }
        }

        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is DemoDbContext db && NewEntries(db) is { Count: > 0 } entries)
        {
            EnsureNoOwnedTransaction(db);
            db.AuditTransaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
            try
            {
                foreach (var chain in InLockOrder(entries))
                {
                    await LockAsync(db, chain.Key, cancellationToken);
                    var last = await db.AuditLog.AsNoTracking().Where(entry => entry.TenantId == chain.Key)
                        .OrderByDescending(entry => entry.Seq).Select(entry => new ChainHead(entry.Seq, entry.Hash))
                        .FirstOrDefaultAsync(cancellationToken);
                    Link(chain, last);
                }
            }
            catch
            {
                await EndOwnedAsync(db, commit: false);
                AuditInterceptor.Forget(db);
                throw;
            }
        }

        return result;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        EndOwned(eventData.Context, commit: true);
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        await EndOwnedAsync(eventData.Context, commit: true);
        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => EndOwned(eventData.Context, commit: false);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default) =>
        EndOwnedAsync(eventData.Context, commit: false);

    public override void SaveChangesCanceled(DbContextEventData eventData) => EndOwned(eventData.Context, commit: false);

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default) =>
        EndOwnedAsync(eventData.Context, commit: false);

    /// <summary>
    /// A save that fails before EF starts writing (no key, a lock it can't get) never reaches <c>SaveChangesFailed</c>,
    /// so the entries are taken back here too. Chains are locked in a fixed order (platform first, then by tenant) so two
    /// saves that touch the same chains can't deadlock.
    /// </summary>
    private static IEnumerable<IGrouping<Guid?, AuditLogEntry>> InLockOrder(List<AuditLogEntry> entries) =>
        entries.GroupBy(entry => entry.TenantId).OrderBy(chain => chain.Key.HasValue).ThenBy(chain => chain.Key);

    private static void EnsureNoOwnedTransaction(DemoDbContext db)
    {
        if (db.AuditTransaction is not null)
        {
            throw new InvalidOperationException("A save in this scope is already linking audit entries; use one context per scope.");
        }
    }

    internal static string LockResource(Guid? tenantId) => $"audit-chain:{tenantId?.ToString("N") ?? "platform"}";

    private static List<AuditLogEntry> NewEntries(DbContext db) =>
        [.. db.ChangeTracker.Entries<AuditLogEntry>().Where(entry => entry.State == EntityState.Added).Select(entry => entry.Entity)];

    private void Link(IEnumerable<AuditLogEntry> chain, ChainHead? last)
    {
        var key = keys.Current(SigningKeyPurposes.AuditChain);
        var seq = last?.Seq ?? 0;
        var previous = last?.Hash ?? AuditChain.Genesis;
        foreach (var entry in chain)
        {
            entry.Seq = ++seq;
            entry.PrevHash = previous;
            entry.KeyId = key.Id;
            entry.ChainVersion = AuditChain.CurrentVersion;
            entry.Hash = AuditChain.Hash(entry, key.Secret.Span);
            previous = entry.Hash;
        }
    }

    private static void Lock(DbContext db, Guid? tenantId)
    {
        using var command = LockCommand(db, tenantId, out var status);
        command.ExecuteNonQuery();
        EnsureLocked(tenantId, status);
    }

    private static async Task LockAsync(DbContext db, Guid? tenantId, CancellationToken cancellationToken)
    {
        await using var command = LockCommand(db, tenantId, out var status);
        await command.ExecuteNonQueryAsync(cancellationToken);
        EnsureLocked(tenantId, status);
    }

    private static DbCommand LockCommand(DbContext db, Guid? tenantId, out DbParameter status)
    {
        var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandText = "sp_getapplock";
        command.CommandType = CommandType.StoredProcedure;
        Add(command, "@Resource", LockResource(tenantId));
        Add(command, "@LockMode", "Exclusive");
        Add(command, "@LockOwner", "Transaction");
        Add(command, "@LockTimeout", (int)_lockTimeout.TotalMilliseconds);
        status = Add(command, "@Result", null);
        status.DbType = DbType.Int32;
        status.Direction = ParameterDirection.ReturnValue;
        return command;
    }

    private static DbParameter Add(DbCommand command, string name, object? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
        return parameter;
    }

    private static void EnsureLocked(Guid? tenantId, DbParameter status)
    {
        switch ((int)status.Value!)
        {
            case >= 0:
                return;
            case -1:
                throw new TimeoutException($"The audit chain {LockResource(tenantId)} stayed locked for {_lockTimeout.TotalSeconds} seconds.");
            case DeadlockVictimException.LockStatus:
                throw new DeadlockVictimException($"Locking the audit chain {LockResource(tenantId)} ended in a deadlock.");
            case var code:
                throw new InvalidOperationException($"Locking the audit chain {LockResource(tenantId)} failed with sp_getapplock status {code}.");
        }
    }

    internal static void EndOwned(DbContext? context, bool commit)
    {
        if (context is not DemoDbContext { AuditTransaction: { } transaction } db)
        {
            return;
        }

        db.AuditTransaction = null;
        try
        {
            if (commit)
            {
                transaction.Commit();
            }
        }
        finally
        {
            transaction.Dispose();
        }
    }

    internal static async Task EndOwnedAsync(DbContext? context, bool commit)
    {
        if (context is not DemoDbContext { AuditTransaction: { } transaction } db)
        {
            return;
        }

        db.AuditTransaction = null;
        try
        {
            if (commit)
            {
                await transaction.CommitAsync(CancellationToken.None);
            }
        }
        finally
        {
            await transaction.DisposeAsync();
        }
    }

    private sealed record ChainHead(long Seq, byte[] Hash);
}
