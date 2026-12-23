using Demo.Data;
using Demo.Platform.Payments;
using Microsoft.EntityFrameworkCore;

namespace Demo.Features.Payments;

/// <summary>Which of the platform's provider accounts takes a restaurant's payments.</summary>
public static class PaymentAccounts
{
    /// <summary>The account of the restaurant's market (D10.1).</summary>
    public static Task<PaymentAccount> PaymentAccountOfAsync(this DemoDbContext db, Guid tenantId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Tenants.Where(tenant => tenant.Id == tenantId)
            .Join(db.PaymentAccounts, tenant => tenant.Market, account => account.Market, (_, account) => account)
            .AsNoTracking()
            .SingleAsync(cancellationToken);
    }
}
