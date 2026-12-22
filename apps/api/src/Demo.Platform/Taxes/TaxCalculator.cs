using Demo.Platform.Monetary;

namespace Demo.Platform.Taxes;

/// <summary>
/// Tax from a store's own rates (D10.5): each tax is rounded once for the order, then shared between the lines that bear it.
/// </summary>
public sealed class TaxCalculator : ITaxCalculator
{
    public TaxResult Calculate(TaxRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Lines.Any(line => line.Amount.Minor < 0 || line.Amount.Currency != request.Currency))
        {
            throw new ArgumentException("Each line needs an amount of zero or more in the order's currency.", nameof(request));
        }

        IReadOnlyList<TaxCharge> taxes = [.. request.Taxes.Select(tax => Charge(tax, request))];
        var lines = Sum(request.Lines.Select(line => line.Amount), request.Currency);
        var total = Sum(taxes.Select(tax => tax.Tax), request.Currency);

        return request.PricesIncludeTax
            ? new(true, lines - total, total, lines, taxes)
            : new(false, lines, total, lines + total, taxes);
    }

    private static TaxCharge Charge(TaxComponent tax, TaxRequest request)
    {
        // Added up before dividing: shares that don't end, such as elevenths, could add up to just under half a cent.
        var exact = request.Lines.GroupBy(line => line.Kind)
            .Sum(lines => ExactTax(tax, lines.Sum(line => line.Amount.Amount), lines.Key, request));
        var rounded = Money.Round(exact, request.Currency);
        IReadOnlyList<decimal> shares = [.. request.Lines.Select(line => ExactTax(tax, line.Amount.Amount, line.Kind, request))];
        var taxable = Sum(request.Lines.Where(line => tax.AppliesTo.Contains(line.Kind)).Select(line => line.Amount), request.Currency);

        return new(tax.Code, tax.Name, tax.Rate, taxable, rounded, shares.Count == 0 ? [] : rounded.Allocate(shares));
    }

    /// <summary>The tax on an amount before rounding. Taxes inside a price share the same net amount.</summary>
    private static decimal ExactTax(TaxComponent tax, decimal amount, TaxCategoryKind kind, TaxRequest request)
    {
        if (!tax.AppliesTo.Contains(kind))
        {
            return 0;
        }

        return request.PricesIncludeTax
            ? amount * tax.Rate / (1 + request.Taxes.Where(other => other.AppliesTo.Contains(kind)).Sum(other => other.Rate))
            : amount * tax.Rate;
    }

    private static Money Sum(IEnumerable<Money> amounts, string currency) =>
        amounts.Aggregate(Money.Zero(currency), (sum, amount) => sum + amount);
}
