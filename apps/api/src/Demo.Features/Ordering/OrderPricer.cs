using Demo.Features.Menus;
using Demo.Features.Taxes;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Taxes;

namespace Demo.Features.Ordering;

/// <summary>The one place that works out what an order costs: a quote shows it and checkout charges it (D10.3).</summary>
public sealed class OrderPricer(ITaxCalculator taxes)
{
    public async Task<PricedOrder> PriceAsync(StoreTerms terms, Cart cart, EnteredPromo? promo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(cart);
        var items = terms.Menu.Categories.SelectMany(category => category.Items).DistinctBy(item => item.Item.Id).ToDictionary(item => item.Item.Id);
        var taxable = new List<TaxableLine>();
        var parts = new List<Range>();
        IReadOnlyList<PricedLine> lines =
        [
            .. cart.Lines.Select(line =>
            {
                var start = taxable.Count;
                var priced = PriceLine(terms, items.GetValueOrDefault(line.MenuItemId), line, taxable);
                parts.Add(start..taxable.Count);
                return priced;
            }),
        ];
        var subtotal = lines.Aggregate(Money.Zero(terms.Currency), (sum, line) => sum + line.Total);
        var pricedPromo = promo is null ? null : PricePromo(promo, subtotal);
        var discount = pricedPromo?.Discount ?? Money.Zero(terms.Currency);
        var discounted = subtotal - discount;
        IReadOnlyList<Money> shares = discount.Minor == 0 ? [.. taxable.Select(_ => discount)] : discount.Allocate([.. taxable.Select(part => part.Amount.Amount)]);
        taxable = [.. taxable.Zip(shares, (part, share) => part with { Amount = part.Amount - share })];
        var fee = cart.Type == OrderType.Delivery ? Money.FromMinor(terms.Payments.DeliveryFeeMinor, terms.Currency) : null;
        var feeAt = taxable.Count;
        if (fee is not null)
        {
            taxable.Add(new(fee, TaxCategoryKind.DeliveryFee));
        }

        var surcharge = terms.Surcharge is { } rule ? Money.Round(discounted.Amount * rule.Percent / 100, terms.Currency) : null;
        if (surcharge is { Minor: 0 })
        {
            surcharge = null;
        }

        if (surcharge is not null)
        {
            taxable.Add(new(surcharge, TaxCategoryKind.Surcharge));
        }

        var problems = new List<OrderProblem>();
        if (!terms.Menu.IsOpen)
        {
            problems.Add(OrderProblem.StoreClosed);
        }

        if (!terms.Ordering.Accepts(cart.Source, cart.Type, isScheduled: cart.PickupAtUtc is not null))
        {
            problems.Add(OrderProblem.OrderTypeOff);
        }

        if (subtotal.Minor > Cart.MaxSubtotal(terms.Currency).Minor)
        {
            problems.Add(OrderProblem.CartTooLarge);
        }

        if (TipOf(terms, cart.Tip, discounted) is not { } tip)
        {
            problems.Add(OrderProblem.TipNotOffered);
            tip = Money.Zero(terms.Currency);
        }

        if (pricedPromo is { Problem: not null })
        {
            problems.Add(OrderProblem.PromoCodeNotUsable);
        }

        var tax = await taxes.CalculateAsync(new(terms.PricesIncludeTax, terms.Currency, terms.Taxes, taxable), cancellationToken);
        return new(
            terms.PricesIncludeTax,
            [.. lines.Zip(parts, (line, part) => line with { Discount = shares.Take(part).Aggregate(Money.Zero(terms.Currency), (sum, share) => sum + share), Taxes = SharesOf(tax, part) })],
            subtotal,
            pricedPromo,
            fee,
            surcharge is null ? null : new(terms.Surcharge!.LineName, surcharge, SharesOf(tax, ^1..)),
            tip,
            tax.Tax,
            tax.Total + tip,
            tax.Taxes,
            fee is null ? [] : SharesOf(tax, feeAt..(feeAt + 1)),
            problems);
    }

    /// <summary>What each tax takes from some of the taxed amounts; nothing when there are none.</summary>
    private static IReadOnlyList<TaxShare> SharesOf(TaxResult tax, Range part) => part.Start.Equals(part.End)
        ? []
        : [.. tax.Taxes.Select(charge => charge.ByLine.Take(part).Aggregate((sum, share) => new(sum.Taxable + share.Taxable, sum.Tax + share.Tax)))];

    /// <summary>What the code takes off the items, or why it can't be used.</summary>
    private static PricedPromo PricePromo(EnteredPromo promo, Money subtotal)
    {
        var minimum = promo.Code?.MinimumMinor is { } minor ? Money.FromMinor(minor, subtotal.Currency) : null;
        var problem = promo.Problem ?? (subtotal.Minor < minimum?.Minor ? PromoProblem.BelowMinimum : null);
        return new(
            promo.Code?.Id,
            promo.Code?.Code ?? promo.Text,
            problem is null ? promo.Code!.DiscountOn(subtotal) : Money.Zero(subtotal.Currency),
            minimum,
            problem);
    }

    /// <summary>The tip, worked out after the discount and before delivery, surcharge and tax; <see langword="null"/> when the store doesn't offer it.</summary>
    private static Money? TipOf(StoreTerms terms, CartTip? tip, Money items) => tip switch
    {
        null or { Percent: null, Amount: null or { Minor: 0 } } => Money.Zero(terms.Currency),
        _ when !terms.Payments.TipsEnabled => null,
        { Percent: { } percent } => terms.Payments.TipPercentages.Contains(percent) ? Money.Round(items.Amount * percent / 100, terms.Currency) : null,
        _ => tip.Amount,
    };

    /// <summary>Prices a line, and adds what it sells to <paramref name="taxable"/>: a choice can be taxed unlike its item.</summary>
    private static PricedLine PriceLine(StoreTerms terms, ResolvedItem? item, CartLine line, List<TaxableLine> taxable)
    {
        var zero = Money.Zero(terms.Currency);
        if (item is null)
        {
            return new(line.MenuItemId, null, line.Quantity, [], zero, zero, zero, [], LineProblem.NotOnMenu);
        }

        var chosen = item.Groups.SelectMany(group => Charged(group, line.OptionIds, zero)).ToList();
        IReadOnlyList<PricedOption> options = [.. chosen.Select(choice => new PricedOption(choice.Option.Option.Id, choice.Option.Option.Name, choice.Price, choice.Option.IsSoldOut))];
        if (ProblemOf(item, line, chosen.ConvertAll(choice => choice.Option)) is { } problem)
        {
            return new(line.MenuItemId, item.Item.Name, line.Quantity, options, zero, zero, zero, [], problem);
        }

        var unit = chosen.Aggregate(item.Price, (sum, choice) => sum + choice.Price);
        taxable.Add(new(item.Price * line.Quantity, terms.TaxKinds[item.Item.TaxCategoryId]));
        taxable.AddRange(chosen.Select(choice =>
            new TaxableLine(choice.Price * line.Quantity, terms.TaxKinds[choice.Option.Option.TaxCategoryId ?? item.Item.TaxCategoryId])));
        return new(line.MenuItemId, item.Item.Name, line.Quantity, options, unit, unit * line.Quantity, zero, [], null);
    }

    private static LineProblem? ProblemOf(ResolvedItem item, CartLine line, List<ResolvedOption> chosen)
    {
        if (item.IsSoldOut)
        {
            return LineProblem.SoldOut;
        }

        if (chosen.Count < line.OptionIds.Count)
        {
            return LineProblem.ChoiceNotOffered;
        }

        if (chosen.Exists(option => option.IsSoldOut))
        {
            return LineProblem.ChoiceSoldOut;
        }

        return item.Groups.All(group => group.Options.Count(chosen.Contains) is var count && count >= group.MinSelections && !(count > group.MaxSelections))
            ? null
            : LineProblem.WrongChoices;
    }

    /// <summary>A group's chosen options and what each adds: the dearest are the free ones, as the storefront shows.</summary>
    private static IEnumerable<(ResolvedOption Option, Money Price)> Charged(ResolvedGroup group, IReadOnlyList<Guid> optionIds, Money zero)
    {
        var chosen = group.Options.Where(option => optionIds.Contains(option.Option.Id)).ToList();
        var free = chosen.OrderByDescending(option => option.PriceDelta.Minor).Take(group.Group.FreeSelections).ToHashSet();
        return chosen.Select(option => (option, free.Contains(option) ? zero : option.PriceDelta));
    }
}
