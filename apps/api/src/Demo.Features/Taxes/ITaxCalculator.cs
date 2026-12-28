using Demo.Platform.Monetary;
using Demo.Platform.Taxes;

namespace Demo.Features.Taxes;

/// <summary>Works out the tax on an order (D22.2). An outside tax service can take the built-in rates' place here.</summary>
public interface ITaxCalculator
{
    Task<TaxResult> CalculateAsync(TaxRequest request, CancellationToken cancellationToken);
}

/// <summary>An amount to tax: a line after its discounts, or a charge such as delivery.</summary>
public sealed record TaxableLine(Money Amount, TaxCategoryKind Kind);

/// <param name="PricesIncludeTax">Whether the amounts already hold the tax.</param>
/// <param name="Currency">The currency of every amount.</param>
/// <param name="Taxes">The taxes in force on the order's date, from <see cref="TaxComponent.InForce"/>.</param>
/// <param name="Lines">What is sold.</param>
public sealed record TaxRequest(bool PricesIncludeTax, string Currency, IReadOnlyList<TaxComponent> Taxes, IReadOnlyList<TaxableLine> Lines);

/// <summary>One tax on the order. A tax that applied to nothing is kept, at zero.</summary>
/// <param name="Code">Which tax it is.</param>
/// <param name="Name">What receipts call it.</param>
/// <param name="Rate">The rate as a fraction.</param>
/// <param name="Taxable">The amounts it applied to, added up.</param>
/// <param name="Tax">The tax, rounded once for the whole order.</param>
/// <param name="ByLine">Each line's share, in the order of the lines. The shares add up to <paramref name="Tax"/>.</param>
public sealed record TaxCharge(string Code, string Name, decimal Rate, Money Taxable, Money Tax, IReadOnlyList<TaxShare> ByLine);

/// <summary>One line's share of a tax.</summary>
/// <param name="Taxable">What the tax applied to; zero when it doesn't apply to the line.</param>
/// <param name="Tax">The tax on it.</param>
/// <param name="Applies">Whether the line bears the tax, also when nothing is left of it to tax.</param>
public sealed record TaxShare(Money Taxable, Money Tax, bool Applies)
{
    /// <summary>What the tax would apply to without the order's discounts.</summary>
    public Money Undiscounted { get; init; } = Taxable;
}

/// <param name="PricesIncludeTax">Whether <paramref name="Total"/> is the lines' own sum, with the tax inside it.</param>
/// <param name="Net">The order without its tax.</param>
/// <param name="Tax">Every tax added up.</param>
/// <param name="Total">What the customer pays.</param>
/// <param name="Taxes">Each tax by itself, as it is filed.</param>
public sealed record TaxResult(bool PricesIncludeTax, Money Net, Money Tax, Money Total, IReadOnlyList<TaxCharge> Taxes);
