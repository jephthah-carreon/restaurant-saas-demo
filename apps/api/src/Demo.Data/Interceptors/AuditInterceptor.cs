using System.Reflection;
using Demo.Data.Audit;
using Demo.Platform.Audit;
using Demo.Platform.Data;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Demo.Data.Interceptors;

/// <summary>
/// Adds one audit entry for every tenant business row (the <c>app</c> schema) a save adds, changes or deletes, with the
/// changed fields before and after, in the same transaction as the change (D5.3 (1)). A save with such rows and no audit
/// context fails before anything is sent, and a save whose audit entry can't be written fails as a whole. Registered
/// after the tenant stamping, so added rows already carry their tenant.
/// </summary>
public sealed class AuditInterceptor(AuditContextHolder audit, TimeProvider timeProvider) : SaveChangesInterceptor
{
    private static readonly HashSet<string> _bookkeeping =
    [
        nameof(ITenantOwned.TenantId),
        nameof(IHasStandardColumns.CreatedAtUtc),
        nameof(IHasStandardColumns.CreatedBy),
        nameof(IHasStandardColumns.UpdatedAtUtc),
        nameof(IHasStandardColumns.UpdatedBy),
    ];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Capture(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Capture(eventData.Context);
        return ValueTask.FromResult(result);
    }

    internal static bool IsAudited(IEntityType entityType) =>
        entityType.GetSchema() == Schemas.App && typeof(ITenantOwned).IsAssignableFrom(entityType.ClrType);

    private void Capture(DbContext? context)
    {
        if (context is not DemoDbContext db)
        {
            return;
        }

        var changed = db.ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && IsAudited(entry.Metadata))
            .ToList();
        if (changed.Count == 0)
        {
            return;
        }

        var actor = audit.Current ?? throw new AuditContextMissingException(
            $"Saving a {changed[0].Metadata.ClrType.Name} needs an audit context, and none is set for this scope.");
        var now = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var entry in changed)
        {
            var fields = FieldsOf(entry);
            if (entry.State == EntityState.Modified && fields.Count == 0)
            {
                continue;
            }

            db.AuditLog.Add(new AuditLogEntry
            {
                Id = SequentialIds.New(),
                TenantId = (Guid?)entry.Property(nameof(ITenantOwned.TenantId)).CurrentValue,
                OccurredAtUtc = now,
                ActorType = actor.ActorType,
                ActorId = actor.ActorId,
                ActorName = actor.ActorName,
                UserId = actor.UserId,
                SupportSessionId = actor.SupportSessionId,
                IpAddress = actor.IpAddress,
                UserAgent = actor.UserAgent,
                TraceId = actor.TraceId,
                Action = $"{ActionSubject(entry.Metadata)}.{Verb(entry)}",
                EntityType = entry.Metadata.ClrType.Name,
                EntityKey = KeyOf(entry),
                Changes = AuditChanges.ToJson(fields),
            });
        }
    }

    private static List<FieldChange> FieldsOf(EntityEntry entry) => entry.Properties
        .Where(property => !property.Metadata.IsPrimaryKey()
            && !property.Metadata.IsConcurrencyToken
            && !_bookkeeping.Contains(property.Metadata.Name))
        .Where(property => entry.State != EntityState.Modified
            || (property.IsModified && !Equals(property.OriginalValue, property.CurrentValue)))
        .Select(property => new FieldChange(
            property.Metadata.Name,
            entry.State == EntityState.Added ? null : property.OriginalValue,
            entry.State == EntityState.Deleted ? null : property.CurrentValue,
            property.Metadata.PropertyInfo?.GetCustomAttribute<PersonalDataAttribute>() is not null))
        .ToList();

    private static string Verb(EntityEntry entry)
    {
        if (entry.State == EntityState.Modified
            && entry.Metadata.FindProperty(nameof(IArchivable.ArchivedAtUtc)) is not null
            && entry.Property(nameof(IArchivable.ArchivedAtUtc)) is { IsModified: true } archived)
        {
            return archived.CurrentValue is null ? "restored" : "archived";
        }

        return entry.State switch
        {
            EntityState.Added => "created",
            EntityState.Deleted => "deleted",
            _ => "updated",
        };
    }

    private static string ActionSubject(IEntityType entityType) =>
        string.Concat(char.ToLowerInvariant(entityType.ClrType.Name[0]), entityType.ClrType.Name[1..]);

    private static string KeyOf(EntityEntry entry) => string.Join(
        '/',
        entry.Metadata.FindPrimaryKey()!.Properties
            .Where(property => property.Name != nameof(ITenantOwned.TenantId))
            .Select(property => entry.Property(property.Name).CurrentValue));
}
