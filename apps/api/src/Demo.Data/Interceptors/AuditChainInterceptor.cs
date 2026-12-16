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

    private IDbContextTransaction? _owned;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is DemoDbContext db && NewEntries(db) is { Count: > 0 } entries)
        {
            _owned = db.Database.CurrentTransaction is null ? db.Database.BeginTransaction() : null;
            try
            {
                foreach (var chain in entries.GroupBy(entry => entry.TenantId))
                {
                    Lock(db, chain.Key);
                    var last = db.AuditLog.AsNoTracking().Where(entry => entry.TenantId == chain.Key)
                        .OrderByDescending(entry => entry.Seq).Select(entry => new ChainHead(entry.Seq, entry.Hash)).FirstOrDefault();
                    Link(chain, last);
                }
            }
            catch
            {
                EndOwned(commit: false);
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
            _owned = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
            try
            {
                foreach (var chain in entries.GroupBy(entry => entry.TenantId))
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
                await EndOwnedAsync(commit: false, CancellationToken.None);
                throw;
            }
        }

        return result;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        EndOwned(commit: true);
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        await EndOwnedAsync(commit: true, cancellationToken);
        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => EndOwned(commit: false);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default) =>
        EndOwnedAsync(commit: false, CancellationToken.None);

    public override void SaveChangesCanceled(DbContextEventData eventData) => EndOwned(commit: false);

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default) =>
        EndOwnedAsync(commit: false, CancellationToken.None);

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
        if ((int)status.Value! < 0)
        {
            throw new TimeoutException($"The audit chain {LockResource(tenantId)} stayed locked for {_lockTimeout.TotalSeconds} seconds.");
        }
    }

    private void EndOwned(bool commit)
    {
        if (_owned is null)
        {
            return;
        }

        var transaction = _owned;
        _owned = null;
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

    private async Task EndOwnedAsync(bool commit, CancellationToken cancellationToken = default)
    {
        if (_owned is null)
        {
            return;
        }

        var transaction = _owned;
        _owned = null;
        try
        {
            if (commit)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        finally
        {
            await transaction.DisposeAsync();
        }
    }

    private sealed record ChainHead(long Seq, byte[] Hash);
}
