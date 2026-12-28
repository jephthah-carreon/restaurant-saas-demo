using Demo.Platform.Ordering;

namespace Demo.UnitTests.Ordering;

/// <summary>What a paid order changes about its customer.</summary>
public sealed class CustomerOrderedTests
{
    private static readonly DateTime _noon = new(2026, 12, 23, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void The_latest_order_brings_its_details()
    {
        var customer = Customer();

        customer.Ordered(Order(_noon.AddHours(1)));

        (customer.OrderCount, customer.LastOrderAtUtc, customer.Name, customer.Phone).ShouldBe((2, _noon.AddHours(1), "New", "2"));
    }

    [Fact]
    public void An_older_order_paid_later_only_counts()
    {
        var customer = Customer();

        customer.Ordered(Order(_noon.AddHours(-1)));

        (customer.OrderCount, customer.LastOrderAtUtc, customer.Name, customer.Phone).ShouldBe((2, _noon, "Old", "1"));
    }

    [Fact]
    public void The_first_order_is_the_first_one_paid_for()
    {
        var customer = Customer();
        customer.OrderCount = 0;

        customer.Ordered(Order(_noon.AddDays(30)));
        customer.Ordered(Order(_noon.AddDays(40)));
        (customer.OrderCount, customer.FirstOrderAtUtc).ShouldBe((2, _noon.AddDays(30)));

        customer.Ordered(Order(_noon.AddDays(20)));
        (customer.OrderCount, customer.FirstOrderAtUtc).ShouldBe((3, _noon.AddDays(20)));
    }

    [Fact]
    public void Erased_details_stay_erased()
    {
        var customer = Customer();
        (customer.Name, customer.Phone, customer.ErasedAtUtc) = (null, null, _noon);

        customer.Ordered(Order(_noon.AddHours(1)));

        (customer.OrderCount, customer.Name, customer.Phone).ShouldBe((2, null, null));
    }

    private static Customer Customer() => new() { Name = "Old", Phone = "1", FirstOrderAtUtc = _noon, LastOrderAtUtc = _noon };

    private static Order Order(DateTime placedAtUtc) => new()
    {
        Number = 1,
        BusinessDate = DateOnly.FromDateTime(placedAtUtc),
        LocalHour = 12,
        PlacedAtUtc = placedAtUtc,
        Source = OrderSource.Web,
        Type = OrderType.Pickup,
        MenuId = Guid.NewGuid(),
        Currency = "USD",
        PricesIncludeTax = false,
        SubtotalMinor = 100,
        ChargesMinor = 0,
        TaxMinor = 0,
        TipMinor = 0,
        TotalMinor = 100,
        CustomerName = "New",
        CustomerPhone = "2",
    };
}
