using System.Globalization;
using System.Text;
using Demo.Platform.Email;
using Demo.Platform.Identity;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Demo.Data.Payments;

/// <summary>The emails a customer gets about an order. Each is saved with the change that causes it (D7.4 (1)).</summary>
public sealed class OrderEmails(DemoDbContext db, IEmailOutbox outbox, IOptions<OrderEmailOptions> options, TimeProvider time)
{
    /// <summary>Confirms a tracked order that was just paid, with a private link to follow it; saved with the caller's next save.</summary>
    public async Task ConfirmAsync(Order order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (order.CustomerEmail is not { } email || EmailSenders.PlainAddress(email) is null)
        {
            return;
        }

        // The store as it is, also when it was archived between the order and its payment.
        var store = await db.Stores.IncludeArchived().Where(row => row.Id == order.StoreId)
            .Select(row => new { row.Name, row.TimeZone })
            .SingleAsync(cancellationToken);
        var tenant = await db.Tenants.Where(row => row.Id == order.TenantId)
            .Select(row => new { row.Name, IsDemo = row.IsSeeded || row.VisitorId != null })
            .SingleAsync(cancellationToken);
        var host = await db.TenantHosts.Where(row => row.TenantId == order.TenantId)
            .OrderByDescending(row => row.IsPrimary).ThenBy(row => row.CreatedAtUtc)
            .Select(row => row.Host)
            .FirstAsync(cancellationToken);
        var lines = await db.Set<OrderLine>().Where(line => line.OrderId == order.Id && line.MenuItemId != null)
            .OrderBy(line => line.SortOrder)
            .Select(line => new { line.Id, line.ParentLineId, line.Name, line.Quantity, line.TotalMinor, Options = line.Options.OrderBy(option => option.SortOrder).Select(option => option.Name).ToList() })
            .ToListAsync(cancellationToken);

        var (token, hash) = AccountTokens.New();
        order.EmailTokenHash = hash;

        var body = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"Thank you for your order at {tenant.Name}.\n\n")
            .Append(CultureInfo.InvariantCulture, $"Order {order.Number} at {store.Name}\n");
        foreach (var line in lines)
        {
            body.Append(line.ParentLineId is null ? "" : "   ")
                .Append(CultureInfo.InvariantCulture, $"{line.Quantity} x {line.Name}")
                .Append(line.Options.Count > 0 ? $" ({string.Join(", ", line.Options)})" : "");
            if (line.ParentLineId is null)
            {
                var price = Money.FromMinor(lines.Where(row => row.Id == line.Id || row.ParentLineId == line.Id).Sum(row => row.TotalMinor), order.Currency);
                body.Append(CultureInfo.InvariantCulture, $": {price.Amount:0.00}");
            }

            body.Append('\n');
        }

        var total = Money.FromMinor(order.TotalMinor, order.Currency);
        body.Append(CultureInfo.InvariantCulture, $"Total paid: {total.Amount:0.00} {total.Currency}\n\n");
        if (order.PickupAtUtc is { } pickup)
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(pickup, TimeZoneInfo.FindSystemTimeZoneById(store.TimeZone));
            body.Append(pickup > time.GetUtcNow().UtcDateTime
                ? string.Create(CultureInfo.InvariantCulture, $"Pick it up at {local:h:mm tt}.\n\n")
                : string.Create(CultureInfo.InvariantCulture, $"Your payment reached us after the pickup time you chose, {local:h:mm tt}. Ask the store when you can pick it up.\n\n"));
        }

        // After the #, so the token never reaches a server's log.
        body.Append(CultureInfo.InvariantCulture, $"Follow your order: https://{host}/orders#token={token}\n\n")
            .Append("Anyone with this link can see the order, so keep it to yourself.");
        // Only the number: a name can be too long for a subject, and nothing here may stop the payment from being saved.
        outbox.Enqueue(new(email, $"Order {order.Number} is confirmed", body.ToString(), Demo: options.Value.StayInApp || tenant.IsDemo), order.Id);
    }
}
