namespace Demo.Platform.Reporting;

/// <summary>An item sold on a paid order, or given back, as <see cref="SalesEntry"/> counts them.</summary>
public sealed class ProductEntry : ProductAmounts
{
    public Guid OrderId { get; private set; }
}
