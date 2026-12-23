using Demo.Platform.Identity;
using Demo.Platform.Ordering;

namespace Demo.Features.Ordering;

/// <summary>Finding an order by the token in one of its private links (D10.3 (5)).</summary>
public static class OrderTokens
{
    /// <summary>The order that the browser's or the email's token belongs to, or none.</summary>
    public static IQueryable<Order> WithToken(this IQueryable<Order> orders, string token)
    {
        var hash = AccountTokens.Hash(token);
        return orders.Where(order => order.TrackingTokenHash == hash || order.EmailTokenHash == hash);
    }
}
