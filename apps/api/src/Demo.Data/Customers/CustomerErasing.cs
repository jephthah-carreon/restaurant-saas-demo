using System.Runtime.CompilerServices;
using System.Text.Json;
using Demo.Data.Audit;
using Demo.Platform.Actors;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data.Customers;

/// <summary>What became of erasing a customer.</summary>
public enum CustomerErasure
{
    /// <summary>Nothing personal is left of them, also when that was so before.</summary>
    Erased,

    /// <summary>One of their orders isn't finished, so the kitchen or the driver still needs the details.</summary>
    OrderUnderWay,

    NotFound,
}

/// <summary>
/// Empties the personal details of customers and their orders (D9.5 (4)). Amounts, items, taxes and payments stay, so the
/// reports do too. What staff wrote as a reason stays in the audit log, which can't be changed.
/// </summary>
public sealed class CustomerErasing(DemoDbContext db, BulkAudit bulk, ITenantContext tenant, ICurrentActor actor, TimeProvider time)
{
    /// <summary>What a comp's reason becomes; the column must have one.</summary>
    public const string ErasedReason = "Erased";

    /// <summary>Held while a customer is erased or gets another order, so no order can join one who is being erased.</summary>
    public static string LockName(Guid customerId) => $"customer:{customerId}";

    public async Task<CustomerErasure> EraseAsync(Guid customerId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockUntilCommitAsync(LockName(customerId), cancellationToken);
        if (await db.Customers.AsTracking().SingleOrDefaultAsync(row => row.Id == customerId, cancellationToken) is not { } customer)
        {
            return CustomerErasure.NotFound;
        }

        if (customer.ErasedAtUtc is not null)
        {
            return CustomerErasure.Erased;
        }

        var orders = await db.Orders.Where(order => order.CustomerId == customerId)
            .Select(order => new { order.Id, order.Status })
            .ToListAsync(cancellationToken);
        if (orders.Exists(order => !OrderSteps.IsFinished(order.Status)))
        {
            return CustomerErasure.OrderUnderWay;
        }

        var utc = time.GetUtcNow().UtcDateTime;
        customer.Erase(utc);
        await bulk.ExecuteSqlAsync(
            EmptyOrders([.. orders.Select(order => order.Id)], utc),
            new("customer.erased", nameof(Customer), customerId.ToString("D"), Details: new { Orders = orders.Count }),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return CustomerErasure.Erased;
    }

    /// <summary>Empties each column marked as personal on the orders and what belongs to them. The rows it reports are the orders.</summary>
    private FormattableString EmptyOrders(IReadOnlyList<Guid> orderIds, DateTime utc)
    {
        var tenantId = tenant.TenantId ?? throw new InvalidOperationException("Emptying orders needs a tenant.");
        return FormattableStringFactory.Create(
            """
            DECLARE @tenant uniqueidentifier = {0}, @utc datetime2 = {1}, @by uniqueidentifier = {2};
            DECLARE @orders TABLE (Id uniqueidentifier NOT NULL PRIMARY KEY);
            SET NOCOUNT ON;
            INSERT @orders SELECT CAST([value] AS uniqueidentifier) FROM OPENJSON({3});

            SET NOCOUNT OFF;
            UPDATE o SET
                CustomerName = NULL, CustomerEmail = NULL, CustomerPhone = NULL,
                AddressLine1 = NULL, AddressLine2 = NULL, AddressCity = NULL, AddressRegion = NULL, AddressPostalCode = NULL,
                AddressLatitude = NULL, AddressLongitude = NULL, Instructions = NULL,
                TrackingTokenHash = NULL, EmailTokenHash = NULL,
                DetailsErasedAtUtc = @utc, UpdatedAtUtc = @utc, UpdatedBy = @by
            FROM app.[Order] AS o JOIN @orders AS ids ON ids.Id = o.Id WHERE o.TenantId = @tenant;

            SET NOCOUNT ON;
            UPDATE j SET TrackingUrl = NULL, CourierName = NULL, CourierPhone = NULL
            FROM app.DeliveryJob AS j JOIN @orders AS ids ON ids.Id = j.OrderId WHERE j.TenantId = @tenant;

            UPDATE r SET Note = NULL, UpdatedAtUtc = @utc, UpdatedBy = @by
            FROM app.Refund AS r JOIN @orders AS ids ON ids.Id = r.OrderId WHERE r.TenantId = @tenant AND r.Note IS NOT NULL;

            UPDATE d SET Reason = {4}
            FROM app.OrderDiscount AS d JOIN @orders AS ids ON ids.Id = d.OrderId WHERE d.TenantId = @tenant AND d.Reason IS NOT NULL;

            DELETE e FROM ops.OutgoingEmail AS e JOIN @orders AS ids ON ids.Id = e.OrderId WHERE e.TenantId = @tenant;
            """,
            tenantId, utc, actor.Id, JsonSerializer.Serialize(orderIds), ErasedReason);
    }
}
