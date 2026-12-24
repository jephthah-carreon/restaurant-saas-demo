using Demo.Platform.Monetary;
using Demo.Platform.Ordering;

namespace Demo.UnitTests.Ordering;

public sealed class PromoCodeTests
{
    [Theory]
    [InlineData(" welcome-10 ", "WELCOME-10")]
    [InlineData("ABC", "ABC")]
    [InlineData("AB", null)]
    [InlineData("TEN OFF", null)]
    [InlineData("ÉTÉ25", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_code_is_letters_digits_and_hyphens_in_capitals(string? typed, string? kept) => PromoCode.Clean(typed).ShouldBe(kept);

    [Fact]
    public void A_code_has_up_to_40_characters()
    {
        PromoCode.Clean(new string('A', 40)).ShouldNotBeNull();
        PromoCode.Clean(new string('A', 41)).ShouldBeNull();
    }

    [Theory]
    [InlineData(15, null, 1003, 150)]
    [InlineData(50, null, 1003, 502)]
    [InlineData(null, 500L, 1003, 500)]
    [InlineData(null, 1500L, 1003, 1003)]
    [InlineData(null, 1500L, 0, 0)]
    public void It_takes_off_a_percent_or_an_amount_but_never_more_than_the_items_cost(int? percent, long? amountMinor, long items, long off) =>
        new PromoCode { Code = "SPRING", Currency = "USD", Percent = percent, AmountMinor = amountMinor }.DiscountOn(Money.FromMinor(items, "USD")).Minor.ShouldBe(off);
}
