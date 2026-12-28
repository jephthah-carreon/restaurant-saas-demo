using Demo.Platform.Monetary;
using Demo.Platform.Taxes;

namespace Demo.Features.Taxes;

/// <summary>
/// Tax from a store's own rates (D10.5): each tax is rounded once for the order, then shared between the lines that bear it.
/// </summary>
public sealed class TaxCalculator : ITaxCalculator
{
    public Task<TaxResult> CalculateAsync(TaxRequest request, CancellationToken cancellationToken) => Task.FromResult(Calculate(request));

    public static TaxResult Calculate(TaxRequest request)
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
        IReadOnlyList<decimal> shares = [.. request.Lines.Select(line => ExactTax(tax, line.Amount.Amount, line.Kind, request))];
        var rounded = Money.Round(shares.Sum(), request.Currency);
        IReadOnlyList<Money> taxable = [.. request.Lines.Select(line => tax.AppliesTo.Contains(line.Kind) ? line.Amount : Money.Zero(request.Currency))];
        IReadOnlyList<TaxShare> byLine = shares.Count == 0
            ? []
            : [.. request.Lines.Zip(taxable, rounded.Allocate(shares)).Select(part => new TaxShare(part.Second, part.Third, tax.AppliesTo.Contains(part.First.Kind)))];

        return new(tax.Code, tax.Name, tax.Rate, Sum(taxable, request.Currency), rounded, byLine);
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
