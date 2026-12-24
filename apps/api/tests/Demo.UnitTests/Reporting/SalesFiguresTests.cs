using Demo.Features.Reporting;

namespace Demo.UnitTests.Reporting;

public sealed class SalesFiguresTests
{
    [Fact]
    public void Net_and_collected_follow_from_the_other_figures()
    {
        var figures = new SalesFigures
        {
            Currency = "USD",
            Orders = 3,
            GrossMinor = 10_000,
            DiscountMinor = 1_000,
            RefundMinor = 500,
            TaxMinor = 700,
            TipMinor = 300,
            FeeMinor = 499,
        };

        (figures.NetMinor, figures.CollectedMinor).ShouldBe((8_500, 9_999));
    }

    [Theory]
    [InlineData(3, 1_000, 333L)]
    [InlineData(8, 1_004, 126L)]
    [InlineData(2, -101, -51L)]
    [InlineData(0, -500, null)]
    public void The_average_order_is_net_sales_for_each_order_to_the_cent(int orders, long net, long? average) =>
        (new SalesFigures { Currency = "USD", Orders = orders, GrossMinor = net }.AverageOrder?.Minor).ShouldBe(average);
}
