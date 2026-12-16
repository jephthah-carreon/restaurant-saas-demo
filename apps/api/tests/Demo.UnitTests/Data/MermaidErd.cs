using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Demo.UnitTests.Data;

/// <summary>Draws the database tables of an EF model as a Mermaid entity-relationship diagram, in a stable order.</summary>
internal static class MermaidErd
{
    private static readonly Dictionary<string, string> _schemaColours = new(StringComparer.Ordinal)
    {
        ["platform"] = "fill:#A0C4FB,stroke:#6A8BBF,color:#14315E",
        ["identity"] = "fill:#B3E65F,stroke:#84AC43,color:#2F440B",
        ["app"] = "fill:#FFE86D,stroke:#CBB333,color:#574900",
        ["audit"] = "fill:#F5B7B1,stroke:#C0817B,color:#5B1F1A",
        ["ops"] = "fill:#DDDDD8,stroke:#A8A8A0,color:#434339",
    };

    public static string Write(IRelationalModel model)
    {
        var tables = model.Tables.OrderBy(table => table.Schema, StringComparer.Ordinal)
            .ThenBy(table => table.Name, StringComparer.Ordinal).ToList();
        var duplicate = tables.GroupBy(table => table.Name).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Two schemas have a table named {duplicate.Key}; the ERD names tables without their schema.");
        }

        var erd = new StringBuilder("erDiagram\n");
        foreach (var schema in tables.Select(table => table.Schema ?? "dbo").Distinct())
        {
            var colour = _schemaColours.GetValueOrDefault(schema)
                ?? throw new InvalidOperationException($"Schema {schema} has no colour in the ERD key.");
            erd.Append(CultureInfo.InvariantCulture, $"    classDef {schema} {colour}\n");
        }

        foreach (var table in tables)
        {
            erd.Append(CultureInfo.InvariantCulture, $"    {table.Name} {{\n");
            foreach (var column in Columns(table))
            {
                erd.Append(CultureInfo.InvariantCulture, $"        {BaseType(column.StoreType)} {column.Name}{Keys(table, column)}");
                erd.Append(column.IsNullable ? " \"null\"\n" : "\n");
            }

            erd.Append("    }\n");
        }

        foreach (var (table, link) in tables
            .SelectMany(table => table.ForeignKeyConstraints.Select(link => (table, link)))
            .OrderBy(pair => pair.link.PrincipalTable.Name, StringComparer.Ordinal)
            .ThenBy(pair => pair.table.Name, StringComparer.Ordinal)
            .ThenBy(pair => pair.link.Name, StringComparer.Ordinal))
        {
            var optional = link.Columns.Any(column => column.IsNullable);
            var unique = UniqueColumnSets(table).Any(key => key.SequenceEqual(link.Columns));
            var columns = string.Join(", ", link.Columns.Select(column => column.Name));
            erd.Append(CultureInfo.InvariantCulture,
                $"    {link.PrincipalTable.Name} {(optional ? "|o" : "||")}--{(unique ? "o|" : "o{")} {table.Name} : \"{columns}\"\n");
        }

        foreach (var group in tables.GroupBy(table => table.Schema ?? "dbo"))
        {
            erd.Append(CultureInfo.InvariantCulture, $"    class {string.Join(",", group.Select(table => table.Name))} {group.Key}\n");
        }

        return erd.ToString();
    }

    private static IEnumerable<IColumn> Columns(ITable table)
    {
        var keyColumns = table.PrimaryKey?.Columns ?? [];
        return keyColumns.Concat(table.Columns.Where(column => !keyColumns.Contains(column))
            .OrderBy(column => column.Name, StringComparer.Ordinal));
    }

    private static string Keys(ITable table, IColumn column)
    {
        var keys = new List<string>();
        if (table.PrimaryKey?.Columns.Contains(column) ?? false)
        {
            keys.Add("PK");
        }

        if (table.ForeignKeyConstraints.Any(link => link.Columns.Contains(column)))
        {
            keys.Add("FK");
        }

        if (UniqueColumnSets(table).Where(key => key != table.PrimaryKey?.Columns)
            .Any(key => key.Count == 1 && key[0] == column))
        {
            keys.Add("UK");
        }

        return keys.Count == 0 ? string.Empty : " " + string.Join(",", keys);
    }

    private static IEnumerable<IReadOnlyList<IColumn>> UniqueColumnSets(ITable table) =>
        table.UniqueConstraints.Select(key => key.Columns)
            .Concat(table.Indexes.Where(index => index.IsUnique && index.Filter is null).Select(index => index.Columns));

    private static string BaseType(string storeType)
    {
        var bracket = storeType.IndexOf('(', StringComparison.Ordinal);
        return bracket < 0 ? storeType : storeType[..bracket];
    }
}
