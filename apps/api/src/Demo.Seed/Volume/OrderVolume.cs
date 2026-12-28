using Demo.Data;
using Demo.Features.DemoRestaurants;
using Demo.Features.Ordering;
using Demo.Features.Taxes;
using Demo.Platform.Audit;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;

namespace Demo.Seed.Volume;

/// <summary>
/// Makes up a restaurant's orders: more at lunch and dinner, on weekends, in summer and in December, and more each year.
/// Tax and refunds are worked out by the code that checkout and staff use. Each day has a random source of its own.
/// </summary>
internal sealed class OrderVolume(VolumeOptions options, VolumeRestaurant restaurant)
{
    private const int DeliveryFeeMinor = 499;

    private const double GrowthPerYear = 0.12;

    // Sunday first, as DayOfWeek counts.
    private static readonly double[] _weekdays = [1.15, 0.75, 0.80, 0.90, 1.00, 1.40, 1.50];

    private static readonly double[] _months = [0.85, 0.90, 0.95, 1.00, 1.02, 1.08, 1.12, 1.10, 0.98, 0.97, 1.00, 1.20];

    /// <summary>How busy each hour is; an hour the store is closed counts as none.</summary>
    private static readonly double[] _hours = [.. Enumerable.Range(0, 24).Select(hour => hour switch
    {
        12 or 13 => 10d,
        18 or 19 => 12d,
        11 or 17 or 20 => 6d,
        14 or 21 => 3d,
        >= 15 and < 17 => 2d,
        >= 8 and < 11 => 1d,
        _ => 0d,
    })];

    private static readonly double[] _itemCounts = [25, 35, 22, 13, 5];

    /// <summary>The percentages a store offers unless it chose others.</summary>
    private static readonly List<int> _tips = new StorePaymentSettings().TipPercentages;

    private static readonly RefundReason[] _reasons = [RefundReason.Quality, RefundReason.WrongItem, RefundReason.Late, RefundReason.Other];

    /// <summary>How many orders each day gets. They add up to exactly <see cref="VolumeOptions.Orders"/>.</summary>
    public IReadOnlyList<(DateOnly Day, int Orders)> Days()
    {
        var days = Enumerable.Range(0, options.Days).Select(options.FirstDay.AddDays).ToList();
        var weights = days.Select(day => restaurant.Stores.Any(store => OpenHours(store, day).Any(hour => hour > 0))
            ? _weekdays[(int)day.DayOfWeek] * _months[day.Month - 1] * (1 + (GrowthPerYear * (day.DayNumber - options.FirstDay.DayNumber) / 365)) * (0.9 + (0.2 * On(day).NextDouble()))
            : 0).ToList();
        var total = weights.Sum();
        var (soFar, given) = (0d, 0);
        return [.. days.Zip(weights, (day, weight) =>
        {
            soFar += weight;
            var until = (int)((options.Orders * (soFar / total)) + 0.5);
            var orders = until - given;
            given = until;
            return (day, orders);
        })];
    }

    /// <summary>The orders of a day, each finished, with its lines, taxes, payment, history and refunds.</summary>
    public IReadOnlyList<Order> OrdersOf(DateOnly day, int count)
    {
        var random = On(day);
        // The count of the day was drawn from the same source.
        random.NextDouble();
        var stores = restaurant.Stores.Select(store => (Store: store, Hours: OpenHours(store, day), Taxes: TaxComponent.InForce(store.Taxes, day)))
            .Where(store => store.Hours.Any(hour => hour > 0)).ToList();
        // The first store is the busiest.
        var shares = stores.Select((_, index) => 1d / (index + 1)).ToArray();
        return
        [
            .. Enumerable.Range(0, count)
                .Select(_ =>
                {
                    var store = Pick(random, shares);
                    return (Store: store, Hour: Pick(random, stores[store].Hours), Second: random.Next(3600));
                })
                .OrderBy(order => order.Store).ThenBy(order => order.Hour).ThenBy(order => order.Second)
                .GroupBy(order => order.Store)
                .SelectMany(orders => orders.Select((order, index) => Make(
                    random, stores[order.Store].Store, stores[order.Store].Taxes, day, order.Hour, order.Second, index + 1))),
        ];
    }

    private Order Make(Random random, VolumeStore store, IReadOnlyList<TaxComponent> taxes, DateOnly day, int hour, int second, int number)
    {
        var type = random.NextDouble() switch { < 0.12 => OrderType.Delivery, < 0.55 => OrderType.Pickup, _ => OrderType.DineIn };
        var source = type == OrderType.Delivery ? OrderSource.Web
            : random.NextDouble() switch { < 0.5 => OrderSource.Web, < 0.85 => OrderSource.Pos, _ => OrderSource.Kiosk };
        var items = new List<VolumeItem>();
        var wanted = Math.Min(Pick(random, _itemCounts) + 1, restaurant.Items.Count);
        while (items.Count < wanted)
        {
            var item = restaurant.Items[PopularItem(random)];
            if (!items.Contains(item))
            {
                items.Add(item);
            }
        }

        var sold = items.Select(item => (Item: item, Quantity: random.NextDouble() < 0.85 ? 1 : 2)).ToList();
        var subtotal = sold.Sum(line => line.Item.PriceMinor * line.Quantity);
        var discount = random.NextDouble() < 0.06 && subtotal >= (restaurant.Promo.MinimumMinor ?? 0) ? restaurant.Promo.DiscountOn(Of(subtotal)).Minor : 0;
        var shares = Of(discount).Allocate([.. sold.Select(line => (decimal)(line.Item.PriceMinor * line.Quantity))]);
        List<(OrderLineKind Kind, Guid? ItemId, string Name, int Quantity, long Price, long Discount, TaxCategoryKind Tax)> lines =
            [.. sold.Zip(shares, (line, share) => (OrderLineKind.Item, (Guid?)line.Item.Id, line.Item.Name, line.Quantity, line.Item.PriceMinor, share.Minor, line.Item.Tax))];
        var fee = type == OrderType.Delivery ? DeliveryFeeMinor : 0;
        if (fee > 0)
        {
            lines.Add((OrderLineKind.DeliveryFee, null, "Delivery", 1, fee, 0, TaxCategoryKind.DeliveryFee));
        }

        var tax = TaxCalculator.Calculate(new(
            restaurant.PricesIncludeTax, restaurant.Currency, taxes, [.. lines.Select(line => new TaxableLine(Of((line.Price * line.Quantity) - line.Discount), line.Tax))]));
        var tip = !restaurant.PricesIncludeTax && random.NextDouble() < 0.6
            ? Money.Round(Of(subtotal - discount).Amount * _tips[random.Next(_tips.Count)] / 100, restaurant.Currency).Minor
            : 0;
        var placed = TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(hour, 0)).AddSeconds(second), TimeZoneInfo.FindSystemTimeZoneById(store.TimeZone));
        var order = new Order
        {
            Id = SequentialIds.New(),
            StoreId = store.Id,
            MenuId = restaurant.MenuId,
            Number = number,
            BusinessDate = day,
            LocalHour = hour,
            PlacedAtUtc = placed,
            Source = source,
            Type = type,
            AddressLine1 = type == OrderType.Delivery ? "1 Example Street" : null,
            Currency = restaurant.Currency,
            PricesIncludeTax = restaurant.PricesIncludeTax,
            SubtotalMinor = subtotal,
            ChargesMinor = fee,
            DiscountMinor = discount,
            TaxMinor = tax.Tax.Minor,
            TipMinor = tip,
            TotalMinor = tax.Total.Minor + tip,
        };
        if (discount > 0)
        {
            order.Discounts.Add(new() { Kind = OrderDiscountKind.PromoCode, Code = restaurant.Promo.Code, PromoCodeId = restaurant.Promo.Id, AmountMinor = discount, CreatedAtUtc = placed });
        }

        order.Taxes.AddRange(tax.Taxes.Select((charge, index) => new OrderTax
        {
            Id = SequentialIds.New(),
            Code = charge.Code,
            Name = charge.Name,
            Rate = charge.Rate,
            TaxableMinor = charge.Taxable.Minor,
            TaxMinor = charge.Tax.Minor,
            SortOrder = index,
        }));
        order.Lines.AddRange(lines.Select((line, index) => new OrderLine
        {
            Id = SequentialIds.New(),
            Kind = line.Kind,
            MenuItemId = line.ItemId,
            Name = line.Name,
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
        order.Payments.Add(new() { Id = SequentialIds.New(), Provider = "volume", AmountMinor = order.TotalMinor, Method = "card" });
        Finish(random, order);
        return order;
    }

    /// <summary>Takes the order to its end: most reach the customer, few are never paid or cancelled, and some money goes back.</summary>
    private void Finish(Random random, Order order)
    {
        var at = order.PlacedAtUtc;
        var ending = random.NextDouble();
        if (ending < 0.01)
        {
            order.ExpireUnpaid(at.AddMinutes(30));
            return;
        }

        order.MarkPaid(at = at.AddMinutes(1), ActorType.System);
        order.Payments[0].Status = PaymentState.Succeeded;
        order.Payments[0].PaidAtUtc = at;
        if (ending < 0.015)
        {
            order.CancelPaid(at.AddMinutes(3), ActorType.System, null);
            GiveBack(OrderRefunding.Everything(order));
            return;
        }

        while (OrderSteps.After(order.Status, order.Type) is [var next, ..])
        {
            order.MoveTo(next, at = at.AddMinutes(random.Next(2, 15)), ActorType.System, null);
        }

        if (random.NextDouble() < 0.02)
        {
            GiveBack(random.Next(3) switch
            {
                0 => OrderRefunding.Everything(order),
                1 => OrderRefunding.OfLines(order, new Dictionary<Guid, int> { [order.Lines[0].Id] = 1 }, 0),
                _ => OrderRefunding.OfAmount(order, Math.Min(500, OrderRefunding.LeftOf(order).AmountMinor), 0),
            });
        }

        void GiveBack(RefundPlan plan)
        {
            // Some of it on the day after, which the reports count on that day.
            var later = random.NextDouble() < 0.3 && order.BusinessDate < options.LastDay ? 1 : 0;
            var refund = new Refund
            {
                Id = SequentialIds.New(),
                PaymentId = order.Payments[0].Id,
                AmountMinor = plan.AmountMinor,
                TipMinor = plan.TipMinor,
                TaxMinor = plan.TaxMinor,
                Reason = _reasons[random.Next(_reasons.Length)],
                BusinessDate = order.BusinessDate.AddDays(later),
                LocalHour = order.LocalHour,
                Lines = [.. plan.Lines],
            };
            order.GiveBack(refund);
            order.Settle(refund, RefundStatus.Succeeded);
        }
    }

    private static double[] OpenHours(VolumeStore store, DateOnly day) =>
        [.. _hours.Select((busy, hour) => store.Hours.Any(period => period.Days.Contains(day.DayOfWeek) && IsOpen(period, hour)) ? busy : 0)];

    /// <summary>Whether it is open that whole hour of the day it opens on.</summary>
    private static bool IsOpen(SeedHours period, int hour)
    {
        var from = new TimeOnly(hour, 0);
        var closesNextDay = period.ClosesAt <= period.OpensAt;
        return from >= period.OpensAt && (closesNextDay || (hour < 23 && from.AddHours(1) <= period.ClosesAt));
    }

    /// <summary>The first items of the menu sell most.</summary>
    private int PopularItem(Random random) => (int)(restaurant.Items.Count * Math.Pow(random.NextDouble(), 1.6));

    private static int Pick(Random random, double[] weights)
    {
        var at = random.NextDouble() * weights.Sum();
        for (var index = 0; index < weights.Length; index++)
        {
            at -= weights[index];
            if (at < 0)
            {
                return index;
            }
        }

        return Array.FindLastIndex(weights, weight => weight > 0);
    }

    private Random On(DateOnly day) => new(unchecked((options.RandomSeed * 397) ^ day.DayNumber));

    private Money Of(long minor) => Money.FromMinor(minor, restaurant.Currency);
}
