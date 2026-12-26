using System.Text.Json;
using Demo.Platform.Json;

namespace Demo.UnitTests.Json;

public sealed class EnumNameJsonConverterTests
{
    private static readonly JsonSerializerOptions _options = CreateOptions();

    public enum Reason
    {
        WrongItem = 0,
        Late = 1,
        Quality = 2,
        Other = 3,
    }

    [Theory]
    [InlineData("\"wrongItem\"", Reason.WrongItem)]
    [InlineData("\"other\"", Reason.Other)]
    public void One_name_is_read_and_written_as_it_is(string json, Reason expected)
    {
        JsonSerializer.Deserialize<Reason>(json, _options).ShouldBe(expected);
        JsonSerializer.Serialize(expected, _options).ShouldBe(json);
    }

    [Theory]
    [InlineData("\"late,quality\"")]
    [InlineData("\"wrongItem, late\"")]
    [InlineData("\"late,\"")]
    [InlineData("\" late\"")]
    [InlineData("\"1\"")]
    [InlineData("\"\"")]
    [InlineData("1")]
    [InlineData("null")]
    [InlineData("\"unknown\"")]
    public void Anything_but_one_name_is_refused(string json) =>
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<Reason>(json, _options));

    [Theory]
    [InlineData("\"Late\"")]
    [InlineData("\"LATE\"")]
    public void A_name_is_read_in_any_case(string json) =>
        JsonSerializer.Deserialize<Reason>(json, _options).ShouldBe(Reason.Late);

    [Fact]
    public void An_optional_value_may_be_null()
    {
        JsonSerializer.Deserialize<Reason?>("null", _options).ShouldBeNull();
        JsonSerializer.Deserialize<Reason?>("\"late\"", _options).ShouldBe(Reason.Late);
    }

    [Fact]
    public void A_value_without_a_name_is_not_written() =>
        Should.Throw<JsonException>(() => JsonSerializer.Serialize((Reason)7, _options));

    [Fact]
    public void Names_work_as_keys()
    {
        var counts = new Dictionary<Reason, int> { [Reason.WrongItem] = 2 };

        var json = JsonSerializer.Serialize(counts, _options);

        json.ShouldBe("""{"wrongItem":2}""");
        JsonSerializer.Deserialize<Dictionary<Reason, int>>(json, _options).ShouldBe(counts);
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<Dictionary<Reason, int>>("""{"late,other":2}""", _options));
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        JsonDefaults.Apply(options);
        return options;
    }
}
