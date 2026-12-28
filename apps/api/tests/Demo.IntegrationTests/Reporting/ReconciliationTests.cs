using Demo.Features.Ordering;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Reporting;

/// <summary>
/// Weeks of made-up trading, after which every row of every summary must be what a second way of working it out says, to the
/// cent (D12.1 (4)). That second way is <see cref="Expected"/>: C# over the saved orders, which shares nothing with the SQL.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class ReconciliationTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int Steps = 60;

    private static readonly DateTimeOffset _start = new(2026, 11, 2, 0, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _time = new(_start);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("Sydney", 1)]
    [InlineData("Sydney", 2)]
    [InlineData("Chicago", 3)]
    [InlineData("Austin", 4)]
    public async Task Summaries_equal_the_orders_whatever_happened(string taxes, int seed)
    {
        // A failure names its seed, and the same seed does the same again.
#pragma warning disable CA5394
        var random = new Random(seed);
        var preset = taxes switch { "Sydney" => TaxPresets.Sydney, "Chicago" => TaxPresets.Chicago, _ => TaxPresets.Austin };
        var place = await SalesRows.AddPlaceAsync(sql, "shop", preset, stores: 2, items: 5, combos: 1);
        var orders = new List<Guid>();
        for (var step = 0; step < Steps; step++)
        {
            _time.Advance(TimeSpan.FromMinutes(random.Next(10, 900)));
            if (step == Steps / 2)
            {
                await ChangeCloseoutHourAsync(place);
            }

            if (orders.Count < 5 || random.Next(3) > 0)
            {
                var sale = await AnySaleAsync(place, random);
                orders.Add(await SalesRows.SellAsync(sql, place, sale, SalesRows.TaxInPart));
            }
            else
            {
                await ChangeAsync(place, orders[random.Next(orders.Count)], random);
            }

            // Most changes come after their day was summed up, and some before.
            if (random.Next(6) == 0)
            {
                await RefreshAsync();
            }
        }
#pragma warning restore CA5394

        await RefreshAsync();

        await SalesRows.InTenantAsync(sql, place.TenantId, async db =>
        {
            var expected = Expected.Of(await db.Orders.AsSplitQuery()
                .Include(order => order.Taxes)
                .Include(order => order.Lines).ThenInclude(line => line.Taxes).ThenInclude(share => share.OrderTax)
                .Include(order => order.Refunds).ThenInclude(refund => refund.Lines).ThenInclude(line => line.Taxes)
                .ToListAsync(Ct));
            expected.Refunds.ShouldBeGreaterThan(3, "the made-up trading has to have something to get wrong");
            expected.UnusedPayments.ShouldBeGreaterThan(0);
            expected.LinesTaxedInPart.ShouldBeGreaterThan(0);
            expected.PartsGivenBack.ShouldBeGreaterThan(0);
            Rows((await db.SalesDays.ToListAsync(Ct)).ToDictionary(row => $"{row.StoreId} {row.BusinessDate:O} {row.Source} {row.Type} {row.Currency}", Amounts))
                .ShouldBe(Rows(expected.Days));
            Rows((await db.SalesHours.ToListAsync(Ct)).ToDictionary(row => $"{row.StoreId} {row.BusinessDate:O} {row.LocalHour} {row.Currency}", Amounts))
                .ShouldBe(Rows(expected.Hours));
            Rows((await db.ProductDays.ToListAsync(Ct)).ToDictionary(
                row => $"{row.StoreId} {row.BusinessDate:O} {row.MenuItemId} {row.SoldAsId} {row.Currency}",
                row => (long[])[row.Quantity, row.RefundedQuantity, row.GrossMinor, row.DiscountMinor, row.RefundMinor])).ShouldBe(Rows(expected.Products));
            Rows((await db.TaxDays.ToListAsync(Ct)).ToDictionary(
                row => $"{row.StoreId} {row.BusinessDate:O} {row.Code} {row.Rate:0.######} {row.Currency}",
                row => (long[])[row.TaxableMinor, row.TaxMinor, row.TaxableRefundMinor, row.TaxRefundMinor])).ShouldBe(Rows(expected.Taxes));
            return true;
        });
    }

    private static long[] Amounts(Platform.Reporting.SalesAmounts row) =>
    [
        row.Orders, row.Refunds, row.GrossMinor, row.DiscountMinor, row.RefundMinor, row.TaxMinor, row.TaxRefundMinor,
        row.TipMinor, row.TipRefundMinor, row.FeeMinor, row.FeeRefundMinor,
    ];

    private static List<string> Rows(Dictionary<string, long[]> rows) =>
        [.. rows.Select(row => $"{row.Key}: {string.Join(' ', row.Value)}").Order(StringComparer.Ordinal)];

#pragma warning disable CA5394 // Made-up trading needs no secret numbers.
    private async Task<Sale> AnySaleAsync(SalesPlace place, Random random)
    {
        var store = random.Next(place.Stores.Count);
        var day = await SalesRows.InTenantAsync(sql, place.TenantId, async db =>
            (await db.Stores.SingleAsync(row => row.Id == place.Stores[store], Ct)).TradingDayAt(_time.GetUtcNow().UtcDateTime));
        TaxCategoryKind[] kinds = [TaxCategoryKind.PreparedFood, TaxCategoryKind.PreparedFood, TaxCategoryKind.SoftDrink, TaxCategoryKind.NonTaxable];
        List<Sold> items = [.. Enumerable.Range(0, random.Next(1, 5)).Select(_ => new Sold(random.Next(4), random.Next(1, 4), random.Next(1, 4000), kinds[random.Next(4)]))];
        if (random.Next(3) == 0)
        {
            items.InsertRange(0, [new(0, 1, random.Next(1, 4000)), new(1, 1, random.Next(1, 4000), TaxCategoryKind.NonTaxable)]);
        }

        if (random.Next(3) == 0)
        {
            // Most combos have no money of their own, unless a choice of theirs costs more.
            var (combo, quantity) = (items.Count, random.Next(1, 4));
            items.Add(new(4, quantity, random.Next(3) == 0 ? random.Next(1, 300) : 0));
            items.AddRange(Enumerable.Range(0, random.Next(1, 4)).Select(_ => new Sold(random.Next(4), quantity, random.Next(0, 2000), kinds[random.Next(4)]) { In = combo }));
        }

        var subtotal = items.Sum(item => item.Price * item.Quantity);
        var type = (OrderType[])[OrderType.Pickup, OrderType.Delivery, OrderType.DineIn];
        return new(day.BusinessDate, day.LocalHour, items)
        {
            Store = store,
            Source = random.Next(2) == 0 ? OrderSource.Web : OrderSource.Kiosk,
            Type = type[random.Next(3)],
            Discount = random.Next(4) switch { 0 => random.NextInt64(subtotal + 1), 1 => subtotal / 10, 2 when random.Next(4) == 0 => subtotal, _ => 0 },
            DeliveryFee = random.Next(3) == 0 ? random.Next(1, 900) : 0,
            Surcharge = random.Next(4) == 0 ? random.Next(1, 500) : 0,
            Tip = random.Next(2) == 0 ? random.Next(1, 1000) : 0,
            IsPaid = random.Next(8) > 0,
        };
    }

    private async Task ChangeAsync(SalesPlace place, Guid id, Random random)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var days = await SalesRows.InTenantAsync(sql, place.TenantId, db => db.Stores.ToDictionaryAsync(store => store.Id, store => store.TradingDayAt(now), Ct));
        if (random.Next(4) == 0)
        {
            // A second payment came too late and goes back.
            var late = $"late_{Guid.NewGuid():N}";
            await SalesRows.ChangeAsync(sql, place, id, order =>
                order.Payments.Add(new() { Provider = "test", ProviderPaymentId = late, AmountMinor = order.TotalMinor, Status = PaymentState.Succeeded }));
            await SalesRows.ChangeAsync(sql, place, id, order => order.ReturnUnused(order.Payments.Single(payment => payment.ProviderPaymentId == late), days[order.StoreId]));
            return;
        }

        await SalesRows.ChangeAsync(sql, place, id, order =>
        {
            var day = days[order.StoreId];
            if (order.Status == OrderStatus.AwaitingPayment)
            {
                if (random.Next(2) == 0)
                {
                    order.MarkPaid(now, ActorType.System);
                }
                else
                {
                    order.ExpireUnpaid(now);
                }

                return;
            }

            if (order.Refunds.Find(refund => refund.Status == RefundStatus.Pending) is { } pending)
            {
                order.Settle(pending, random.Next(3) == 0 ? RefundStatus.Failed : RefundStatus.Succeeded);
                return;
            }

            var left = OrderRefunding.LeftOf(order);
            var countable = left.Quantities.Where(line => line.Value > 0).ToList();
            var plan = random.Next(4) switch
            {
                0 when left.AmountMinor > 0 => OrderRefunding.OfAmount(order, random.NextInt64(1, left.AmountMinor + 1), left.TipMinor / 2),
                1 or 2 when countable.Count > 0 => OrderRefunding.OfLines(order, OrderRefunding.WithParts(order, Some()), 0),
                _ => OrderRefunding.Everything(order),
            };
            if (plan.AmountMinor > 0)
            {
                SalesRows.GiveBack(order, plan, day.BusinessDate, day.LocalHour);
            }

            if (order.Status == OrderStatus.Paid && OrderRefunding.LeftOf(order) is { AmountMinor: 0, TipMinor: 0 } && random.Next(2) == 0)
            {
                order.CancelPaid(now, ActorType.System, null);
            }

            // A combo takes its parts with it, so they aren't asked for as well.
            Dictionary<Guid, int> Some()
            {
                var some = countable.Where((_, index) => index == 0 || random.Next(2) == 0).ToDictionary(line => line.Key, line => random.Next(1, line.Value + 1));
                return some.Where(line => order.Lines.Single(row => row.Id == line.Key).ParentLineId is not { } combo || !some.ContainsKey(combo)).ToDictionary();
            }
        });
    }
#pragma warning restore CA5394

    private Task<int> ChangeCloseoutHourAsync(SalesPlace place) => SalesRows.InTenantAsync(sql, place.TenantId, async db =>
    {
        foreach (var store in await db.Stores.AsTracking().ToListAsync(Ct))
        {
            store.SetTradingDay(store.TimeZone, 9, _time.GetUtcNow().UtcDateTime);
        }

        return await db.SaveChangesAsync(Ct);
    });

    private Task RefreshAsync() => SalesRows.RefreshAsync(sql, _time);

    /// <summary>The definitions of D12.2 (1), written down a second time.</summary>
    private sealed class Expected
    {
        public Dictionary<string, long[]> Days { get; } = [];

        public Dictionary<string, long[]> Hours { get; } = [];

        public Dictionary<string, long[]> Products { get; } = [];

        public Dictionary<string, long[]> Taxes { get; } = [];

        public int Refunds { get; private set; }

        public int UnusedPayments { get; private set; }

        public int LinesTaxedInPart { get; private set; }

        public int PartsGivenBack { get; private set; }

        public static Expected Of(IEnumerable<Order> orders)
        {
            var expected = new Expected();
            foreach (var order in orders.Where(order => order.PaymentStatus != PaymentStatus.Unpaid && order.Status is not (OrderStatus.Cancelled or OrderStatus.Expired)))
            {
                expected.AddSale(order);
                expected.UnusedPayments += order.Refunds.Count(refund => refund.Reason == RefundReason.UnusedPayment);
                expected.LinesTaxedInPart += order.Lines.Count(line => line.Taxes.Exists(share => share.TaxableMinor < line.TotalMinor - line.DiscountMinor));
                foreach (var refund in order.Refunds.Where(Counts))
                {
                    expected.AddRefund(order, refund);
                }
            }

            return expected;
        }

        private void AddSale(Order order)
        {
            long gross = 0, discount = 0, fees = 0;
            foreach (var line in order.Lines)
            {
                var net = line.TotalMinor - line.DiscountMinor - TaxInside(order, line);
                if (IsFee(line))
                {
                    fees += net;
                    continue;
                }

                var off = DiscountWithoutTax(order, line);
                gross += net + off;
                discount += off;
                if (line.MenuItemId is { } item)
                {
                    Add(Products, $"{order.StoreId} {order.BusinessDate:O} {item} {SoldAs(order, line)} {order.Currency}", line.Quantity, 0, net + off, off, 0);
                }
            }

            AddSales(order, order.BusinessDate, order.LocalHour, 1, 0, gross, discount, 0, order.TaxMinor, 0, order.TipMinor, 0, fees, 0);
            foreach (var tax in order.Taxes.Where(tax => tax.TaxableMinor > 0))
            {
                var inside = order.Lines.Where(line => line.Taxes.Exists(share => share.OrderTaxId == tax.Id)).Sum(line => TaxInside(order, line));
                Add(Taxes, TaxKey(order, order.BusinessDate, tax), tax.TaxableMinor - inside, tax.TaxMinor, 0, 0);
            }
        }

        private void AddRefund(Order order, Refund refund)
        {
            Refunds++;
            var lines = refund.Lines.Select(part => (Part: part, Line: order.Lines.Single(line => line.Id == part.OrderLineId))).ToList();
            var fees = lines.Where(back => IsFee(back.Line)).Sum(back => back.Part.AmountMinor - back.Part.TaxMinor);
            var goods = lines.Where(back => !IsFee(back.Line)).Sum(back => back.Part.AmountMinor - back.Part.TaxMinor);
            AddSales(order, refund.BusinessDate, refund.LocalHour, 0, 1, 0, 0, goods, 0, refund.TaxMinor, 0, refund.TipMinor, 0, fees);
            foreach (var (part, line) in lines)
            {
                if (line.MenuItemId is { } item)
                {
                    PartsGivenBack += line.Kind == OrderLineKind.ComboPart ? 1 : 0;
                    Add(Products, $"{order.StoreId} {refund.BusinessDate:O} {item} {SoldAs(order, line)} {order.Currency}", 0, part.Quantity, 0, 0, part.AmountMinor - part.TaxMinor);
                }

                foreach (var share in line.Taxes.Where(share => share.TaxableMinor > 0))
                {
                    var before = TaxableOf(order, line, share, order.Refunds.Where(earlier => Counts(earlier) && earlier.CreatedAtUtc < refund.CreatedAtUtc));
                    var after = TaxableOf(order, line, share, order.Refunds.Where(earlier => Counts(earlier) && earlier.CreatedAtUtc <= refund.CreatedAtUtc));
                    var taxable = after - before - (order.PricesIncludeTax ? part.TaxMinor : 0);
                    Add(Taxes, TaxKey(order, refund.BusinessDate, share.OrderTax), 0, 0, taxable, part.Taxes.Where(back => back.OrderTaxId == share.OrderTaxId).Sum(back => back.TaxMinor));
                }
            }
        }

        private void AddSales(Order order, DateOnly day, int hour, params long[] amounts)
        {
            Add(Days, $"{order.StoreId} {day:O} {order.Source} {order.Type} {order.Currency}", amounts);
            Add(Hours, $"{order.StoreId} {day:O} {hour} {order.Currency}", amounts);
        }

        private static void Add(Dictionary<string, long[]> rows, string key, params long[] amounts) =>
            rows[key] = rows.TryGetValue(key, out var sum) ? [.. sum.Zip(amounts, (left, right) => left + right)] : amounts;

        private static string TaxKey(Order order, DateOnly day, OrderTax tax) => $"{order.StoreId} {day:O} {tax.Code} {tax.Rate:0.######} {order.Currency}";

        /// <summary>The combo a part came in, or the item itself.</summary>
        private static Guid? SoldAs(Order order, OrderLine line) => (order.Lines.Find(combo => combo.Id == line.ParentLineId) ?? line).MenuItemId;

        private static bool Counts(Refund refund) => refund.Status != RefundStatus.Failed && refund.Reason != RefundReason.UnusedPayment;

        /// <summary>What the tax was on, of all that some refunds gave back for the line.</summary>
        private static long TaxableOf(Order order, OrderLine line, OrderLineTax share, IEnumerable<Refund> refunds)
        {
            var parts = refunds.SelectMany(refund => refund.Lines).Where(part => part.OrderLineId == line.Id).ToList();
            var amount = parts.Sum(part => part.AmountMinor - (order.PricesIncludeTax ? 0 : part.TaxMinor));
            return Cents((decimal)amount * share.TaxableMinor / (line.TotalMinor - line.DiscountMinor));
        }

        private static bool IsFee(OrderLine line) => line.Kind is OrderLineKind.DeliveryFee or OrderLineKind.Surcharge;

        private static long TaxInside(Order order, OrderLine line) => order.PricesIncludeTax ? line.Taxes.Sum(share => share.TaxMinor) : 0;

        /// <summary>The discount less the tax that would have been in it, had it been paid.</summary>
        private static long DiscountWithoutTax(Order order, OrderLine line)
        {
            var rate = line.Taxes.Sum(share => share.OrderTax.Rate);
            if (!order.PricesIncludeTax || line.DiscountMinor == 0 || rate == 0)
            {
                return line.DiscountMinor;
            }

            var rated = line.Taxes.Sum(share => share.UndiscountedMinor!.Value * share.OrderTax.Rate) / line.TotalMinor;
            return line.DiscountMinor - Cents(line.DiscountMinor * rated / (1 + rate));
        }

        private static long Cents(decimal amount) => (long)Math.Round(amount, MidpointRounding.AwayFromZero);
    }
}
