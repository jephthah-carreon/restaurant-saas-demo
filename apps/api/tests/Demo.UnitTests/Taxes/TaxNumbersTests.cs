using Demo.Platform.Taxes;

namespace Demo.UnitTests.Taxes;

public sealed class TaxNumbersTests
{
    [Theory]
    [InlineData("ABN", "12345678901", "12 345 678 901")]
    [InlineData("ABN", " 00 000 000 000 ", "00 000 000 000")]
    [InlineData("ABN", "12-345-678-901", "12 345 678 901")]
    [InlineData("GST number", "123456789", "123-456-789")]
    [InlineData("GST number", "12 345 678", "12-345-678")]
    [InlineData("ABN", "1234567890", null)]
    [InlineData("ABN", "123456789012", null)]
    [InlineData("ABN", "1234567890A", null)]
    [InlineData("ABN", "١٢٣٤٥٦٧٨٩٠١", null)]
    [InlineData("GST number", "1234567", null)]
    [InlineData("GST number", "1234567890", null)]
    [InlineData("VAT", "12345678901", null)]
    [InlineData(null, "12345678901", null)]
    public void A_number_is_written_as_its_country_writes_it_or_refused(string? label, string typed, string? written) =>
        TaxNumbers.Read(label, typed).ShouldBe(written);
}
