using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace Demo.Data;

/// <summary>
/// New keys in SQL Server's <c>uniqueidentifier</c> order, the same generator EF uses for <see cref="Guid"/> keys,
/// for rows written outside EF (bulk SQL, seed). Unique across databases; appended to the clustered index.
/// </summary>
public static class SequentialIds
{
    private static readonly SequentialGuidValueGenerator _generator = new();

    public static Guid New() => _generator.Next(null!);
}
