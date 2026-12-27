using System.Data;
using Demo.Data.Interceptors;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Storage;

namespace Demo.Data;

/// <summary>Named locks for writes that must take turns.</summary>
public static class ApplicationLocks
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Waits for every save that is adding to the tenant's audit chain, and holds the next ones back until the open
    /// transaction ends. The platform's chain comes along, in the order in which saves lock the two.
    /// </summary>
    public static async Task LockAuditChainUntilCommitAsync(this DemoDbContext db, Guid tenantId, CancellationToken cancellationToken)
    {
        await db.LockUntilCommitAsync(AuditChainInterceptor.LockResource(null), cancellationToken);
        await db.LockUntilCommitAsync(AuditChainInterceptor.LockResource(tenantId), cancellationToken);
    }

    /// <summary>Holds back every save that adds to the platform's audit chain until the open transaction ends.</summary>
    public static Task LockPlatformAuditChainUntilCommitAsync(this DemoDbContext db, CancellationToken cancellationToken) =>
        db.LockUntilCommitAsync(AuditChainInterceptor.LockResource(null), cancellationToken);

    /// <summary>
    /// Waits for the named lock and holds it until the open transaction ends. Take it before the transaction saves
    /// anything audited: every caller takes its lock before the audit chain's, and the other order could deadlock.
    /// </summary>
    /// <exception cref="InvalidOperationException">No transaction is open, or the lock didn't come free in time.</exception>
    public static Task LockUntilCommitAsync(this DemoDbContext db, string resource, CancellationToken cancellationToken) =>
        db.LockUntilCommitAsync(resource, _timeout, cancellationToken);

    /// <summary>Waits as long as <paramref name="patience"/>, for work in the background that may last longer than a request does.</summary>
    /// <inheritdoc cref="LockUntilCommitAsync(DemoDbContext, string, CancellationToken)"/>
    public static async Task LockUntilCommitAsync(this DemoDbContext db, string resource, TimeSpan patience, CancellationToken cancellationToken)
    {
        var transaction = db.Database.CurrentTransaction?.GetDbTransaction()
            ?? throw new InvalidOperationException("Take a lock inside the transaction it protects.");
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "sp_getapplock";
        command.CommandType = CommandType.StoredProcedure;
        // So the lock gives up first, and says so.
        command.CommandTimeout = Math.Max(command.CommandTimeout, (int)patience.TotalSeconds * 2);
        command.Parameters.Add(new SqlParameter("@Resource", resource));
        command.Parameters.Add(new SqlParameter("@LockMode", "Exclusive"));
        command.Parameters.Add(new SqlParameter("@LockOwner", "Transaction"));
        command.Parameters.Add(new SqlParameter("@LockTimeout", (int)patience.TotalMilliseconds));
        var status = new SqlParameter("@Result", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
        command.Parameters.Add(status);
        await command.ExecuteNonQueryAsync(cancellationToken);
        if ((int)status.Value is var code and < 0)
        {
            if (code == DeadlockVictimException.LockStatus)
            {
                throw new DeadlockVictimException($"Locking {resource} ended in a deadlock.");
            }

            throw new InvalidOperationException($"Locking {resource} failed with sp_getapplock status {code}.");
        }
    }
}
