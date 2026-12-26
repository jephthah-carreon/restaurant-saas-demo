using System.Text.Json;
using System.Text.Json.Serialization;

namespace Demo.Platform.Json;

/// <summary>
/// Writes an enum as its camel-case name and reads exactly one name, in any case. The framework's own converter also reads a list of
/// names, such as <c>"late,other"</c>, and adds them up to a value that may not exist.
/// </summary>
public sealed class EnumNameJsonConverter : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert)
    {
        ArgumentNullException.ThrowIfNull(typeToConvert);
        return typeToConvert.IsEnum;
    }

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(Converter<>).MakeGenericType(typeToConvert))!;

    /// <summary>The name a value has in JSON.</summary>
    public static string NameOf(string member) => JsonNamingPolicy.CamelCase.ConvertName(member);

    private sealed class Converter<T> : JsonConverter<T>
        where T : struct, Enum
    {
        private static readonly Dictionary<string, T> _values =
            Enum.GetNames<T>().ToDictionary(NameOf, Enum.Parse<T>, StringComparer.OrdinalIgnoreCase);

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String ? Find(reader.GetString()) : throw Unknown();

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            writer.WriteStringValue(NameFor(value));

        public override T ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            Find(reader.GetString());

        public override void WriteAsPropertyName(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            writer.WritePropertyName(NameFor(value));

        private static T Find(string? name) =>
            name is not null && _values.TryGetValue(name, out var value) ? value : throw Unknown();

        private static string NameFor(T value) =>
            Enum.GetName(value) is { } name ? NameOf(name) : throw new JsonException($"{value} isn't a {typeof(T).Name}.");

        private static JsonException Unknown() => new($"Send one {typeof(T).Name} by its name.");
    }
}
