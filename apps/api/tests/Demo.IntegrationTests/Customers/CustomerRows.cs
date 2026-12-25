using Demo.IntegrationTests.Reporting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.IntegrationTests.Customers;

/// <summary>Customers and orders with something in every personal column.</summary>
internal static class CustomerRows
{
    public const string Person = "Quillfeather";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Task<Guid> AddCustomerAsync(SqlServerFixture sql, SalesPlace place, DateOnly day, string name = Person) => SalesRows.InTenantAsync(sql, place.TenantId, async db =>
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        var customer = db.Customers.Add(new()
        {
            Name = name,
            Email = email,
            EmailHash = Customer.HashOf(email),
            Phone = "555 0188",
            MarketingConsent = true,
            FirstOrderAtUtc = day.ToDateTime(new(12, 0), DateTimeKind.Utc),
            LastOrderAtUtc = day.ToDateTime(new(12, 0), DateTimeKind.Utc),
            OrderCount = 2,
        }).Entity;
        await db.SaveChangesAsync(Ct);
        return customer.Id;
    });

    /// <summary>An order with something in every personal column, on it and on what belongs to it, and an email about it.</summary>
    public static async Task<Guid> SellAsync(SqlServerFixture sql, SalesPlace place, DateOnly day, Guid customerId, int store, OrderStatus status)
    {
        var comp = new OrderDiscount { Kind = OrderDiscountKind.Comp, Reason = $"{Person} waited", AmountMinor = 100, CreatedAtUtc = DateTime.UtcNow };
        var sale = new Sale(day, 12, [new(0, 1, 1000)])
        {
            Store = store,
            Type = OrderType.Delivery,
            Discount = 100,
            Discounts = [comp],
            IsPaid = status is not (OrderStatus.AwaitingPayment or OrderStatus.Expired),
        };
        var orderId = await SalesRows.SellAsync(sql, place, sale, order =>
        {
            var utc = order.PlacedAtUtc;
            order.CustomerId = customerId;
            Fill(order);
            if (status is OrderStatus.Expired)
            {
                order.ExpireUnpaid(utc);
                return;
            }

            if (status is OrderStatus.Cancelled)
            {
                order.CancelPaid(utc, ActorType.StaffMember, null);
            }

            foreach (var step in new[] { OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.OutForDelivery, OrderStatus.Delivered })
            {
                if (status == step || (status is OrderStatus.OutForDelivery or OrderStatus.Delivered && order.Status != status))
                {
                    order.MoveTo(step, utc, ActorType.StaffMember, null);
                }
            }

            order.DeliveryJobs.ForEach(Fill);
            if (status is OrderStatus.Delivered or OrderStatus.Cancelled)
            {
                var refund = new Refund { PaymentId = order.Payments[0].Id, AmountMinor = 100, Reason = RefundReason.Quality, BusinessDate = day, LocalHour = 13 };
                Fill(refund);
                order.GiveBack(refund);
            }
        });
        await SalesRows.InTenantAsync(sql, place.TenantId, async db =>
        {
            foreach (var about in new Guid?[] { orderId, null })
            {
                if (about is null && await db.OutgoingEmails.AnyAsync(email => email.OrderId == null, Ct))
                {
                    continue;
                }

                db.OutgoingEmails.Add(new() { Id = Guid.NewGuid(), OrderId = about, To = "someone@example.test", Subject = "Order 1 is confirmed", TextBody = Person });
            }

            return await db.SaveChangesAsync(Ct);
        });
        return orderId;
    }

    /// <summary>Puts something in each column marked as personal, so one added later is tested too.</summary>
    private static void Fill(object row)
    {
        foreach (var property in row.GetType().GetProperties().Where(property => property.IsDefined(typeof(PersonalDataAttribute), inherit: false)))
        {
            object value = Nullable.GetUnderlyingType(property.PropertyType) == typeof(decimal) ? 12.5m
                : property.PropertyType == typeof(byte[]) ? System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)
                : property.Name is nameof(Order.AddressPostalCode) or nameof(Order.AddressRegion) ? "TX" : Person;
            property.SetValue(row, value);
        }
    }

    /// <summary>What each personal column of the customer and of what they ordered has in it.</summary>
    public static Task<List<(string Column, string? Value)>> PersonalAsync(SqlServerFixture sql, SalesPlace place, Guid customerId) => SalesRows.InTenantAsync(sql, place.TenantId, async db =>
    {
        var customer = await db.Customers.SingleAsync(row => row.Id == customerId, Ct);
        var orders = await db.Orders.AsSplitQuery().Include(order => order.DeliveryJobs).Include(order => order.Refunds)
            .Where(order => order.CustomerId == customerId).OrderBy(order => order.Id).ToListAsync(Ct);
        return new object[] { customer }.Concat(orders).Concat(orders.SelectMany(order => order.DeliveryJobs)).Concat(orders.SelectMany(order => order.Refunds))
            .SelectMany(row => row.GetType().GetProperties()
                .Where(property => property.IsDefined(typeof(PersonalDataAttribute), inherit: false))
                .Select(property => ($"{row.GetType().Name}.{property.Name}", property.GetValue(row) is byte[] bytes ? Convert.ToHexString(bytes) : property.GetValue(row)?.ToString())))
            .ToList();
    });
}
