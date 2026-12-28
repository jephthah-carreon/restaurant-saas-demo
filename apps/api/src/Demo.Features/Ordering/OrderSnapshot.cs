using Demo.Features.Taxes;
using Demo.Platform.Audit;
using Demo.Platform.Menus;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;

namespace Demo.Features.Ordering;

/// <summary>Makes an order out of a priced cart. It copies everything a receipt needs.</summary>
public static class OrderSnapshot
{
    private const string DeliveryFeeName = "Delivery fee";

    /// <param name="store">The store that sells it.</param>
    /// <param name="terms">What the cart was priced from.</param>
    /// <param name="cart">The cart.</param>
    /// <param name="priced">The cart at the store's prices; it must have no problems.</param>
    /// <param name="number">The order's number, from <see cref="OrderNumbers"/>.</param>
    /// <param name="utc">When it is placed.</param>
    public static Order Of(Store store, StoreTerms terms, Cart cart, PricedOrder priced, int number, DateTime utc)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(cart);
        ArgumentNullException.ThrowIfNull(priced);
        if (!priced.CanBePlaced)
        {
            throw new ArgumentException("A cart with a problem can't become an order.", nameof(priced));
        }

        var day = store.TradingDayAt(utc);
        var order = new Order
        {
            StoreId = store.Id,
            Number = number,
            BusinessDate = day.BusinessDate,
            LocalHour = day.LocalHour,
            PlacedAtUtc = utc,
            Source = cart.Source,
            Type = cart.Type,
            PickupAtUtc = cart.PickupAtUtc,
            MenuId = terms.Menu.Categories[0].Category.MenuId,
            Currency = terms.Currency,
            PricesIncludeTax = priced.PricesIncludeTax,
            ReceiptTitle = terms.TaxProfile?.ReceiptTitle,
            TaxIdLabel = terms.TaxProfile?.TaxIdLabel,
            TaxId = terms.TaxProfile?.TaxId,
            SubtotalMinor = priced.Subtotal.Minor,
            ChargesMinor = (priced.DeliveryFee?.Minor ?? 0) + (priced.Surcharge?.Amount.Minor ?? 0),
            DiscountMinor = priced.Promo?.Discount.Minor ?? 0,
            TaxMinor = priced.Tax.Minor,
            TipMinor = priced.Tip.Minor,
            TotalMinor = priced.Total.Minor,
        };
        order.Taxes.AddRange(priced.Taxes.Select((tax, index) => new OrderTax
        {
            Code = tax.Code,
            Name = tax.Name,
            Rate = tax.Rate,
            TaxableMinor = tax.Taxable.Minor,
            TaxMinor = tax.Tax.Minor,
            SortOrder = index,
        }));
        foreach (var line in priced.Lines)
        {
            if (line.Kind != MenuItemKind.Combo)
            {
                order.Lines.Add(Sold(order, OrderLineKind.Item, line, Guid.Empty, null));
                continue;
            }

            // Its parts name it, so it needs its id before it is saved.
            var comboId = Guid.CreateVersion7();
            order.Lines.Add(Sold(order, OrderLineKind.Combo, line, comboId, null));
            foreach (var part in line.Parts)
            {
                order.Lines.Add(Sold(order, OrderLineKind.ComboPart, part.Line, Guid.Empty, comboId));
            }
        }

        if (priced.DeliveryFee is { } fee)
        {
            order.Lines.Add(Charge(order, OrderLineKind.DeliveryFee, DeliveryFeeName, fee, priced.DeliveryFeeTaxes));
        }

        if (priced.Surcharge is { } surcharge)
        {
            order.Lines.Add(Charge(order, OrderLineKind.Surcharge, surcharge.Name, surcharge.Amount, surcharge.Taxes, surcharge.Percent));
        }

        if (priced.Promo is { } promo)
        {
            order.Discounts.Add(new()
            {
                Kind = OrderDiscountKind.PromoCode,
                Code = promo.Code,
                PromoCodeId = promo.PromoCodeId,
                AmountMinor = promo.Discount.Minor,
                CreatedAtUtc = utc,
            });
        }

        order.History.Add(new() { To = order.Status, AtUtc = utc, ActorType = ActorType.Customer });
        return order;
    }

    private static OrderLine Sold(Order order, OrderLineKind kind, PricedLine line, Guid id, Guid? comboId) => new()
    {
        Id = id,
        ParentLineId = comboId,
        Kind = kind,
        MenuItemId = line.MenuItemId,
        Name = line.Name!,
        Quantity = line.Quantity,
        UnitPriceMinor = line.UnitPrice.Minor,
        TotalMinor = line.Total.Minor,
        DiscountMinor = line.Discount.Minor,
        SortOrder = order.Lines.Count,
        Options =
        [
            .. line.Options.Select((option, position) => new OrderLineOption
            {
                ModifierOptionId = option.ModifierOptionId,
                Name = option.Name,
                PriceMinor = option.Price.Minor,
                SortOrder = position,
            }),
        ],
        Taxes = SharesOf(line.Taxes, order.Taxes),
    };

    private static OrderLine Charge(Order order, OrderLineKind kind, string name, Money amount, IReadOnlyList<TaxShare> taxes, decimal? percent = null) => new()
    {
        Kind = kind,
        Name = name,
        Quantity = 1,
        UnitPriceMinor = amount.Minor,
        TotalMinor = amount.Minor,
        SurchargePercent = percent,
        SortOrder = order.Lines.Count,
        Taxes = SharesOf(taxes, order.Taxes),
    };

    private static List<OrderLineTax> SharesOf(IReadOnlyList<TaxShare> shares, List<OrderTax> taxes) =>
    [
        .. shares.Zip(taxes)
            .Where(pair => pair.First.Applies)
            .Select(pair => new OrderLineTax
            {
                OrderTax = pair.Second,
                UndiscountedMinor = pair.First.Undiscounted.Minor,
                TaxableMinor = pair.First.Taxable.Minor,
                TaxMinor = pair.First.Tax.Minor,
            }),
    ];
}
