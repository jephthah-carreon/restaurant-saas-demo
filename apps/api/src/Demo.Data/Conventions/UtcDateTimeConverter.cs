using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Demo.Data.Conventions;

/// <summary>Stores local times as UTC and reads every <c>datetime2</c> back as UTC.</summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    value => value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value,
    value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
