namespace Demo.Platform.Reporting;

/// <summary>One tax on a paid order, or its part of a refund, as <see cref="SalesEntry"/> counts them.</summary>
public sealed class TaxEntry : TaxAmounts
{
    public Guid OrderId { get; private set; }
}
