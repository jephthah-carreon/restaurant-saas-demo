using System.Text.Json;
using Demo.Platform.Json;

namespace Demo.UnitTests.Json;

public sealed class InstantJsonConverterTests
{
    private static readonly JsonSerializerOptions _options = new() { Converters = { new InstantJsonConverter() } };

    [Fact]
    public void Write_converts_the_instant_to_utc_with_z()
    {
        var instant = new DateTimeOffset(2026, 12, 5, 10, 30, 0, TimeSpan.FromHours(8));

        JsonSerializer.Serialize(instant, _options).ShouldBe("\"2026-12-05T02:30:00Z\"");
    }

    [Fact]
    public void Write_keeps_fractional_seconds()
    {
        var instant = new DateTimeOffset(2026, 12, 5, 2, 30, 0, 125, TimeSpan.Zero);

        JsonSerializer.Serialize(instant, _options).ShouldBe("\"2026-12-05T02:30:00.125Z\"");
    }

    [Theory]
    [InlineData("\"2026-12-05T10:30:00+08:00\"")]
    [InlineData("\"2026-12-05T02:30:00Z\"")]
    public void Read_accepts_an_instant_with_an_offset(string json)
    {
        var instant = JsonSerializer.Deserialize<DateTimeOffset>(json, _options);

        instant.ShouldBe(new DateTimeOffset(2026, 12, 5, 2, 30, 0, TimeSpan.Zero));
        instant.Offset.ShouldBe(TimeSpan.Zero);
    }

    [Theory]
    [InlineData("\"2026-12-05T10:30:00\"")]
    [InlineData("\"2026-12-05\"")]
    public void Read_rejects_an_instant_without_an_offset(string json) =>
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<DateTimeOffset>(json, _options));

    [Theory]
    [InlineData("1764901800")]
    [InlineData("\"next tuesday\"")]
    public void Read_rejects_values_that_are_not_iso_8601_strings(string json) =>
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<DateTimeOffset>(json, _options));
}
