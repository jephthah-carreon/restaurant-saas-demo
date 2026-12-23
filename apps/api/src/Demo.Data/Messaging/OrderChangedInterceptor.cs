using Demo.Platform.Ordering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Demo.Data.Messaging;

/// <summary>
/// Announces every order that a save adds or changes, in the same transaction (D11.1), so no code that changes orders has
/// to remember to.
/// </summary>
public sealed class OrderChangedInterceptor(TimeProvider timeProvider) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Announce(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Announce(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Announce(DbContext? context)
    {
        if (context is not DemoDbContext db)
        {
            return;
        }

        var changed = db.ChangeTracker.Entries<Order>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified)
            .Select(entry => entry.Entity.Id)
            .ToList();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        db.OutboxMessages.AddRange(changed.Select(id => Outbox.Message(new OrderChanged(id), db.ScopeTenantId, now)));
    }
}
