using System.Text.Json;
using System.Text.Json.Serialization;

namespace Demo.Platform.Audit;

/// <summary>One field of a row that a save adds, changes or deletes.</summary>
/// <param name="Field">The property's name.</param>
/// <param name="Before">The value before the save; <see langword="null"/> for an added row.</param>
/// <param name="After">The value after the save; <see langword="null"/> for a deleted row.</param>
/// <param name="IsPersonal">Personal data: recorded as changed, never with its values (D9.5 (3)).</param>
public sealed record FieldChange(string Field, object? Before, object? After, bool IsPersonal);

/// <summary>Writes an audit entry's field changes as the JSON the <c>Changes</c> column holds.</summary>
public static class AuditChanges
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>
    /// <c>[{"field":"Name","before":"Old","after":"New"}, {"field":"Email","changed":true}]</c>: before and after for
    /// ordinary fields, only <c>changed</c> for personal data.
    /// </summary>
    public static string ToJson(IEnumerable<FieldChange> changes) => JsonSerializer.Serialize(
        changes.Select(change => change.IsPersonal
            ? (object)new PersonalField(change.Field, Changed: true)
            : new ValueField(change.Field, change.Before, change.After)),
        _json);

    private sealed record ValueField(string Field, object? Before, object? After);

    private sealed record PersonalField(string Field, bool Changed);
}
