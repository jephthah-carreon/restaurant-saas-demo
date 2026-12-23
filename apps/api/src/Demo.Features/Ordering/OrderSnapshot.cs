using Demo.Features.Taxes;
using Demo.Platform.Audit;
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
            ChargesMinor = priced.DeliveryFee?.Minor ?? 0,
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
        order.Lines.AddRange(priced.Lines.Select((line, index) => new OrderLine
        {
            Kind = OrderLineKind.Item,
            MenuItemId = line.MenuItemId,
            Name = line.Name!,
            Quantity = line.Quantity,
            UnitPriceMinor = line.UnitPrice.Minor,
            TotalMinor = line.Total.Minor,
            SortOrder = index,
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
        }));
        if (priced.DeliveryFee is { } fee)
        {
            order.Lines.Add(new()
            {
                Kind = OrderLineKind.DeliveryFee,
                Name = DeliveryFeeName,
                Quantity = 1,
                UnitPriceMinor = fee.Minor,
                TotalMinor = fee.Minor,
                SortOrder = order.Lines.Count,
                Taxes = SharesOf(priced.DeliveryFeeTaxes, order.Taxes),
            });
        }

        order.History.Add(new() { To = order.Status, AtUtc = utc, ActorType = ActorType.Customer });
        return order;
    }

    private static List<OrderLineTax> SharesOf(IReadOnlyList<TaxShare> shares, List<OrderTax> taxes) =>
    [
        .. shares.Zip(taxes)
            .Where(pair => pair.First.Taxable.Minor > 0)
            .Select(pair => new OrderLineTax { OrderTax = pair.Second, TaxableMinor = pair.First.Taxable.Minor, TaxMinor = pair.First.Tax.Minor }),
    ];
}
