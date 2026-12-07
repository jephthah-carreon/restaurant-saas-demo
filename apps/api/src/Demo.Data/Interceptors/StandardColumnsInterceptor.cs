using Demo.Platform.Actors;
using Demo.Platform.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Demo.Data.Interceptors;

/// <summary>Fills in the standard columns of every added or changed row before it is saved.</summary>
public sealed class StandardColumnsInterceptor(TimeProvider timeProvider, ICurrentActor actor) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Stamp(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Stamp(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Stamp(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var entry in context.ChangeTracker.Entries<IHasStandardColumns>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    Set(entry, nameof(IHasStandardColumns.CreatedAtUtc), now);
                    Set(entry, nameof(IHasStandardColumns.CreatedBy), actor.Id);
                    Set(entry, nameof(IHasStandardColumns.UpdatedAtUtc), now);
                    Set(entry, nameof(IHasStandardColumns.UpdatedBy), actor.Id);
                    break;
                case EntityState.Modified:
                    Set(entry, nameof(IHasStandardColumns.UpdatedAtUtc), now);
                    Set(entry, nameof(IHasStandardColumns.UpdatedBy), actor.Id);
                    entry.Property(nameof(IHasStandardColumns.CreatedAtUtc)).IsModified = false;
                    entry.Property(nameof(IHasStandardColumns.CreatedBy)).IsModified = false;
                    break;
                default:
                    break;
            }
        }
    }

    private static void Set(EntityEntry<IHasStandardColumns> entry, string property, object? value) =>
        entry.Property(property).CurrentValue = value;
}
