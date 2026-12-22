using System.Data;
using System.Data.Common;
using Demo.Platform.Access;
using Demo.Platform.Devices;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Demo.Data.Tenancy;

/// <summary>Something a plan limits.</summary>
public enum PlanLimit
{
    /// <summary>Active stores.</summary>
    Stores,

    /// <summary>Members, open invites included.</summary>
    Staff,

    /// <summary>Devices that aren't disabled.</summary>
    Devices,
}

/// <summary>A limit with no room left.</summary>
/// <param name="Plan">The plan's name.</param>
/// <param name="Max">How many it allows.</param>
public sealed record PlanFull(string Plan, int Max);

/// <summary>Checks the scope's tenant against its plan before a write adds to it.</summary>
public sealed class PlanLimits(DemoDbContext db, ITenantContext tenant, TimeProvider timeProvider)
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);

    /// <summary>The members who take a place on the plan: everyone but those whose invite expired before they accepted it.</summary>
    public static IQueryable<Membership> Staff(DemoDbContext db, DateTime now) =>
        db.Memberships.Where(member => !db.Invites.Any(invite =>
            invite.TenantId == member.TenantId
            && invite.MembershipId == member.Id
            && invite.AcceptedAtUtc == null
            && invite.ExpiresAtUtc <= now));

    /// <summary>The devices that take a place on the plan: every one that isn't disabled, in every store.</summary>
    public static IQueryable<Device> Devices(DemoDbContext db) =>
        db.Devices.IgnoreStoreScope().Where(device => device.Status != DeviceStatus.Disabled);

    /// <summary>
    /// The limit when it has no room for one more, or null when it has. Until the caller's transaction ends, no other
    /// request can check the same limit for this tenant, so two can't take the last place. Check it before the transaction saves anything audited: every caller takes this
    /// lock before the audit chain's, and the other order could deadlock.
    /// </summary>
    /// <exception cref="InvalidOperationException">No transaction is open, or no tenant is set.</exception>
    public async Task<PlanFull?> FullAsync(PlanLimit limit, CancellationToken cancellationToken)
    {
        var transaction = db.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Check a plan limit inside the transaction that adds to it.");
        var tenantId = tenant.TenantId ?? throw new InvalidOperationException("A plan limit needs a tenant.");
        await LockAsync(transaction.GetDbTransaction(), $"plan:{tenantId:N}:{limit}", cancellationToken);
        var plan = await db.Tenants
            .Where(row => row.Id == tenantId)
            .Join(db.Plans, row => row.PlanKey, row => row.Key, (_, row) => row)
            .SingleAsync(cancellationToken);
        var (used, max) = limit switch
        {
            PlanLimit.Stores => (await db.Stores.CountAsync(store => store.Status == StoreStatus.Active, cancellationToken), plan.MaxStores),
            PlanLimit.Staff => (await Staff(db, timeProvider.GetUtcNow().UtcDateTime).CountAsync(cancellationToken), plan.MaxStaff),
            PlanLimit.Devices => (await Devices(db).CountAsync(cancellationToken), plan.MaxDevices),
            _ => throw new ArgumentOutOfRangeException(nameof(limit), limit, "No such plan limit."),
        };
        return used < max ? null : new PlanFull(plan.Name, max);
    }

    private static async Task LockAsync(DbTransaction transaction, string resource, CancellationToken cancellationToken)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "sp_getapplock";
        command.CommandType = CommandType.StoredProcedure;
        command.Parameters.Add(new SqlParameter("@Resource", resource));
        command.Parameters.Add(new SqlParameter("@LockMode", "Exclusive"));
        command.Parameters.Add(new SqlParameter("@LockOwner", "Transaction"));
        command.Parameters.Add(new SqlParameter("@LockTimeout", (int)_lockTimeout.TotalMilliseconds));
        var status = new SqlParameter("@Result", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
        command.Parameters.Add(status);
        await command.ExecuteNonQueryAsync(cancellationToken);
        if ((int)status.Value is var code and < 0)
        {
            throw new InvalidOperationException($"Locking {resource} failed with sp_getapplock status {code}.");
        }
    }
}
