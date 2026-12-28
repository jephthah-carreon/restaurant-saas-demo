using Demo.Data;
using Demo.Data.Reporting;
using Demo.Features.Ordering;
using Demo.Features.Taxes;
using Demo.IntegrationTests.Sql;
using Demo.Jobs;
using Demo.Platform.Audit;
using Demo.Platform.Menus;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Reporting;

/// <summary>A restaurant to sell things in, with the ids its orders need.</summary>
internal sealed record SalesPlace(Guid TenantId, TaxPreset Taxes, Guid MenuId, Guid FoodId, IReadOnlyList<Guid> Stores, IReadOnlyList<Guid> Items);

/// <summary>What is sold: an item by its place in the menu, how many, the price of one, and how it is taxed.</summary>
internal sealed record Sold(int Item, int Quantity, long Price, TaxCategoryKind Tax = TaxCategoryKind.PreparedFood)
{
    /// <summary>The combo this came in, by its place among what is sold.</summary>
    public int? In { get; init; }
}

/// <summary>Orders for the reports, taxed and given back by the code that checkout and staff use.</summary>
internal static class SalesRows
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Adds a restaurant with a menu, of which the last <paramref name="combos"/> items are combos.</summary>
    public static async Task<SalesPlace> AddPlaceAsync(SqlServerFixture sql, string slug, TaxPreset taxes, int stores = 1, int items = 2, int combos = 0)
    {
        var tenant = await TenantRows.AddPlacedTenantAsync(sql, slug);
        await TenantRows.SetMarketAsync(sql, tenant, taxes.Market, taxes.Currency);
        for (var index = 1; index <= stores; index++)
        {
            await TenantRows.AddStoreAsync(sql, tenant, $"{slug}-{index}");
        }

        await TenantRows.ProvisionMenuAsync(sql, tenant);
        return await InTenantAsync(sql, tenant, async db =>
        {
            var food = await db.TaxCategories.Where(category => category.Kind == TaxCategoryKind.PreparedFood).Select(category => category.Id).SingleAsync(Ct);
            var added = Enumerable.Range(1, items).Select(index => new MenuItem
            {
                Name = $"Item {index}",
                BasePrice = 10,
                TaxCategoryId = food,
                Kind = index > items - combos ? MenuItemKind.Combo : MenuItemKind.Standard,
            }).ToList();
            db.MenuItems.AddRange(added);
            await db.SaveChangesAsync(Ct);
            return new SalesPlace(
                tenant,
                taxes,
                await db.Menus.Select(menu => menu.Id).FirstAsync(Ct),
                food,
                await db.Stores.OrderBy(store => store.Slug).Select(store => store.Id).ToListAsync(Ct),
                [.. added.Select(item => item.Id)]);
        });
    }

    public static Task<T> InTenantAsync<T>(SqlServerFixture sql, Guid tenant, Func<DemoDbContext, Task<T>> work) => InTenantAsync(sql, tenant, DbLogin.TenantApi, work);

    public static async Task<T> InTenantAsync<T>(SqlServerFixture sql, Guid tenant, DbLogin login, Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: login);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    /// <summary>Saves a paid order; <paramref name="change"/> can give some of it back or end it first.</summary>
    public static Task<Guid> SellAsync(
        SqlServerFixture sql, SalesPlace place, Sale sale, Action<Order>? change = null) => InTenantAsync(sql, place.TenantId, async db =>
    {
        var storeId = place.Stores[sale.Store];
        var number = await db.Orders.Where(row => row.StoreId == storeId && row.BusinessDate == sale.Day).CountAsync(Ct) + 1;
        var order = Make(place, sale, number);
        order.Payments.Add(new() { Provider = "test", ProviderPaymentId = $"pay_{Guid.NewGuid():N}", AmountMinor = order.TotalMinor, Status = PaymentState.Succeeded });
        db.Orders.Add(order);
        if (sale.IsPaid)
        {
            order.MarkPaid(order.PlacedAtUtc, ActorType.System);
        }

        change?.Invoke(order);
        await db.SaveChangesAsync(Ct);
        return order.Id;
    });

    /// <summary>Changes an order that was saved before.</summary>
    public static Task<int> ChangeAsync(SqlServerFixture sql, SalesPlace place, Guid orderId, Action<Order> change) => InTenantAsync(sql, place.TenantId, async db =>
    {
        change(await db.Orders.AsTracking().AsSplitQuery()
            .Include(order => order.Lines).ThenInclude(line => line.Taxes).ThenInclude(share => share.OrderTax)
            .Include(order => order.Payments)
            .Include(order => order.Refunds).ThenInclude(refund => refund.Lines).ThenInclude(line => line.Taxes)
            .SingleAsync(order => order.Id == orderId, Ct));
        return await db.SaveChangesAsync(Ct);
    });

    public static Refund GiveBack(Order order, RefundPlan plan, DateOnly day, int hour, RefundReason reason = RefundReason.Quality)
    {
        var refund = new Refund
        {
            PaymentId = order.Payments[0].Id,
            AmountMinor = plan.AmountMinor,
            TipMinor = plan.TipMinor,
            TaxMinor = plan.TaxMinor,
            Reason = reason,
            BusinessDate = day,
            LocalHour = hour,
            Lines = [.. plan.Lines],
        };
        order.GiveBack(refund);
        return refund;
    }

    /// <summary>Makes one line of a taxed item and an untaxed one, as an item with a choice that isn't taxed is.</summary>
    public static void TaxInPart(Order order)
    {
        if (order.Lines is [{ Quantity: 1, Taxes.Count: > 0 } line, { Quantity: 1, Kind: OrderLineKind.Item, Taxes.Count: 0 } choice, ..])
        {
            line.UnitPriceMinor += choice.UnitPriceMinor;
            line.TotalMinor += choice.TotalMinor;
            line.DiscountMinor += choice.DiscountMinor;
            order.Lines.Remove(choice);
        }
    }

    /// <summary>Runs the job that keeps the summaries up to date, as the worker does.</summary>
    public static async Task RefreshAsync(SqlServerFixture sql, TimeProvider time)
    {
        await using var services = sql.CreateServices(
            time,
            added =>
            {
                added.AddLogging();
                added.AddScoped<SalesSummaries>();
                added.AddScoped<SalesSummariesJob>();
            },
            login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SalesSummariesJob>().RunAsync(Ct);
    }

    private static Order Make(SalesPlace place, Sale sale, int number)
    {
        var currency = place.Taxes.Currency;
        var inclusive = place.Taxes.Market.PricesIncludeTax();
        var subtotal = sale.Items.Sum(item => item.Price * item.Quantity);
        IReadOnlyList<Money> off = subtotal == 0
            ? [.. sale.Items.Select(_ => Of(0))]
            : Of(sale.Discount).Allocate([.. sale.Items.Select(item => (decimal)(item.Price * item.Quantity))]);
        List<(OrderLineKind Kind, Guid? Item, int Quantity, long Price, long Discount, TaxCategoryKind Tax)> lines =
            [.. sale.Items.Zip(off, (item, share) => (KindOf(item), (Guid?)place.Items[item.Item], item.Quantity, item.Price, share.Minor, item.Tax))];
        if (sale.DeliveryFee > 0)
        {
            lines.Add((OrderLineKind.DeliveryFee, null, 1, sale.DeliveryFee, 0, TaxCategoryKind.DeliveryFee));
        }

        if (sale.Surcharge > 0)
        {
            lines.Add((OrderLineKind.Surcharge, null, 1, sale.Surcharge, 0, TaxCategoryKind.Surcharge));
        }

        var tax = TaxCalculator.Calculate(new(
            inclusive,
            currency,
            TaxComponent.InForce(place.Taxes.ComponentsFor(place.Stores[sale.Store]), sale.Day),
            [.. lines.Select(line => new TaxableLine(Of((line.Price * line.Quantity) - line.Discount), line.Tax))]));
        var order = new Order
        {
            StoreId = place.Stores[sale.Store],
            MenuId = place.MenuId,
            Number = number,
            BusinessDate = sale.Day,
            LocalHour = sale.Hour,
            PlacedAtUtc = sale.Day.ToDateTime(new(sale.Hour, 0), DateTimeKind.Utc),
            Source = sale.Source,
            Type = sale.Type,
            AddressLine1 = "1 Test Street",
            Currency = currency,
            PricesIncludeTax = inclusive,
            SubtotalMinor = subtotal,
            ChargesMinor = sale.DeliveryFee + sale.Surcharge,
            DiscountMinor = sale.Discount,
            TaxMinor = tax.Tax.Minor,
            TipMinor = sale.Tip,
            TotalMinor = tax.Total.Minor + sale.Tip,
        };
        if (sale.Discount > 0)
        {
            order.Discounts.AddRange(sale.Discounts ?? [new() { Kind = OrderDiscountKind.PromoCode, Code = "TEN", AmountMinor = sale.Discount, CreatedAtUtc = order.PlacedAtUtc }]);
        }

        order.Taxes.AddRange(tax.Taxes.Select((charge, index) => new OrderTax
        {
            Code = charge.Code,
            Name = charge.Name,
            Rate = charge.Rate,
            TaxableMinor = charge.Taxable.Minor,
            TaxMinor = charge.Tax.Minor,
            SortOrder = index,
        }));
        var ids = lines.ConvertAll(_ => Guid.NewGuid());
        order.Lines.AddRange(lines.Select((line, index) => new OrderLine
        {
            Id = ids[index],
            ParentLineId = index < sale.Items.Count && sale.Items[index].In is { } combo ? ids[combo] : null,
            Kind = line.Kind,
            MenuItemId = line.Item,
            Name = "Line",
            Quantity = line.Quantity,
            UnitPriceMinor = line.Price,
            TotalMinor = line.Price * line.Quantity,
            DiscountMinor = line.Discount,
            SortOrder = index,
            Taxes =
            [
                .. tax.Taxes.Zip(order.Taxes).Where(pair => pair.First.ByLine[index].Applies).Select(pair => new OrderLineTax
                {
                    OrderTax = pair.Second,
                    UndiscountedMinor = line.Price * line.Quantity,
                    TaxableMinor = pair.First.ByLine[index].Taxable.Minor,
                    TaxMinor = pair.First.ByLine[index].Tax.Minor,
                }),
            ],
        }));
        return order;

        Money Of(long minor) => Money.FromMinor(minor, currency);

        OrderLineKind KindOf(Sold item) => item.In is not null
            ? OrderLineKind.ComboPart
            : sale.Items.Any(part => part.In is { } combo && ReferenceEquals(sale.Items[combo], item)) ? OrderLineKind.Combo : OrderLineKind.Item;
    }
}

/// <summary>An order as a test asks for it.</summary>
internal sealed record Sale(DateOnly Day, int Hour, IReadOnlyList<Sold> Items)
{
    /// <summary>The store, by its place in <see cref="SalesPlace.Stores"/>.</summary>
    public int Store { get; init; }

    public OrderSource Source { get; init; } = OrderSource.Web;

    public OrderType Type { get; init; } = OrderType.Pickup;

    public long Discount { get; init; }

    /// <summary>What <see cref="Discount"/> is made of; one promo code when left out.</summary>
    public IReadOnlyList<OrderDiscount>? Discounts { get; init; }

    public long DeliveryFee { get; init; }

    public long Surcharge { get; init; }

    public long Tip { get; init; }

    public bool IsPaid { get; init; } = true;
}
