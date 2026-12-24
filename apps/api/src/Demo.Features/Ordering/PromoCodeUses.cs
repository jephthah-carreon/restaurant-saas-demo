using Demo.Data;
using Demo.Platform.Identity;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Features.Ordering;

/// <summary>
/// Looks up promo codes and counts their uses. A use is an order with the code that isn't cancelled or expired, so there
/// is nothing to give back when one ends.
/// </summary>
public sealed class PromoCodeUses(DemoDbContext db)
{
    /// <summary>What the customer's code stands for now; <see langword="null"/> when they entered none.</summary>
    /// <param name="store">The store they order at; its calendar says which day it is.</param>
    /// <param name="terms">The store's terms.</param>
    /// <param name="text">What they typed.</param>
    /// <param name="utc">The moment.</param>
    /// <param name="ignoring">Orders to count as if they were gone.</param>
    /// <param name="cancellationToken">Stops the lookup.</param>
    public async Task<EnteredPromo?> FindAsync(
        Store store, StoreTerms terms, string? text, DateTime utc, IReadOnlyCollection<Guid> ignoring, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(terms);
        if (text is null)
        {
            return null;
        }

        var code = terms.TakesPromoCodes && PromoCode.Clean(text) is { } clean
            ? await db.PromoCodes.AsNoTracking().SingleOrDefaultAsync(row => row.Code == clean, cancellationToken)
            : null;
        return new(text, code, code is null ? PromoProblem.NotFound : await ProblemOfAsync(code, store.DateAt(utc), ignoring, cancellationToken));
    }

    /// <summary>Holds off every other order with the code until the transaction ends, so its uses can be counted.</summary>
    public Task LockAsync(Guid promoCodeId, CancellationToken cancellationToken) =>
        db.LockUntilCommitAsync($"promo-code:{promoCodeId}", cancellationToken);

    /// <summary>The customer's own unpaid orders, whose uses of a code are theirs to use again.</summary>
    /// <param name="token">Opens an order of theirs.</param>
    /// <param name="attempt">The key they last tried to order with, for an order whose answer never reached them.</param>
    /// <param name="cancellationToken">Stops the lookup.</param>
    public Task<List<Guid>> HeldByAsync(string? token, Guid? attempt, CancellationToken cancellationToken)
    {
        if (token is null && attempt is null)
        {
            return Task.FromResult(new List<Guid>());
        }

        var hash = token is null ? null : AccountTokens.Hash(token);
        return db.Orders
            .Where(order => order.Status == OrderStatus.AwaitingPayment)
            .Where(order => (hash != null && order.TrackingTokenHash == hash) || (attempt != null && order.CheckoutKey == attempt))
            .Select(order => order.Id)
            .ToListAsync(cancellationToken);
    }

    /// <summary>How many orders of the whole restaurant use each code; a code without any isn't in it.</summary>
    public Task<Dictionary<Guid, int>> CountAsync(CancellationToken cancellationToken) => Uses([])
        .GroupBy(id => id)
        .Select(uses => new { uses.Key, Count = uses.Count() })
        .ToDictionaryAsync(uses => uses.Key, uses => uses.Count, cancellationToken);

    private async Task<PromoProblem?> ProblemOfAsync(PromoCode code, DateOnly today, IReadOnlyCollection<Guid> ignoring, CancellationToken cancellationToken) =>
        today < code.StartsOn ? PromoProblem.NotStarted
        : today > code.EndsOn ? PromoProblem.Ended
        : code.MaxUses is { } max && await Uses(ignoring).CountAsync(id => id == code.Id, cancellationToken) >= max ? PromoProblem.UsedUp
        : null;

    private IQueryable<Guid> Uses(IReadOnlyCollection<Guid> ignoring) => db.Orders.IgnoreStoreScope()
        .Where(order => order.Status != OrderStatus.Cancelled && order.Status != OrderStatus.Expired && !ignoring.Contains(order.Id))
        .SelectMany(order => order.Discounts)
        .Where(discount => discount.PromoCodeId != null)
        .Select(discount => discount.PromoCodeId!.Value);
}
