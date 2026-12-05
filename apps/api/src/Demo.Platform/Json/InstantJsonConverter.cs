using System.Text.Json;
using System.Text.Json.Serialization;

namespace Demo.Platform.Json;

/// <summary>
/// Writes instants as ISO 8601 UTC with a <c>Z</c> suffix and reads only instants that carry an offset.
/// </summary>
public sealed class InstantJsonConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String || !reader.TryGetDateTimeOffset(out var value))
        {
            throw new JsonException("An instant must be an ISO 8601 string.");
        }

        if (reader.TryGetDateTime(out var local) && local.Kind == DateTimeKind.Unspecified)
        {
            throw new JsonException("An instant must include a UTC offset or Z.");
        }

        return value.ToUniversalTime();
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.UtcDateTime);
}
