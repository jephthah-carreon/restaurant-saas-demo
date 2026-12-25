using System.Data;
using Demo.Data;
using Demo.Data.Connections;
using Demo.Platform.Data;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Demo.Seed.Volume;

/// <summary>
/// Writes the rows added to a context with <see cref="SqlBulkCopy"/>: what saving would insert, in a fraction of the time.
/// The database still checks every row. Nothing reaches the audit log and all rows of a copy get the same created and
/// updated time, so it is only for made-up history.
/// </summary>
internal static class AddedRows
{
    /// <summary>Copies them in one transaction and forgets them.</summary>
    public static async Task CopyAsync(DemoDbContext db, Guid tenantId, DateTime writtenAtUtc, CancellationToken cancellationToken)
    {
        var rows = db.ChangeTracker.Entries().Where(entry => entry.State == EntityState.Added).ToLookup(entry => entry.Metadata);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var kind in PrincipalsFirst([.. rows.Select(row => row.Key)]))
        {
            using var table = TableOf(kind, rows[kind], tenantId, writtenAtUtc);
            using var copy = BulkCopies.In(db);
            copy.DestinationTableName = $"[{kind.GetSchema()}].[{kind.GetTableName()}]";
            copy.BulkCopyTimeout = 0;
            foreach (DataColumn column in table.Columns)
            {
                copy.ColumnMappings.Add(column.ColumnName, column.ColumnName);
            }

            await copy.WriteToServerAsync(table, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    /// <summary>In an order in which every row finds the one it points at.</summary>
    private static List<IEntityType> PrincipalsFirst(List<IEntityType> kinds)
    {
        var sorted = new List<IEntityType>();
        while (kinds.Count > 0)
        {
            var next = kinds.First(kind => kind.GetForeignKeys().All(key => key.PrincipalEntityType == kind || !kinds.Contains(key.PrincipalEntityType)));
            sorted.Add(next);
            kinds.Remove(next);
        }

        return sorted;
    }

    private static DataTable TableOf(IEntityType kind, IEnumerable<EntityEntry> rows, Guid tenantId, DateTime writtenAtUtc)
    {
        var columns = kind.GetProperties()
            .Where(property => property.ValueGenerated != ValueGenerated.OnAddOrUpdate && property.GetComputedColumnSql() is null)
            .Select(property => (Property: property, Name: property.GetColumnName(), Mapping: property.GetRelationalTypeMapping()))
            .ToList();
        var table = new DataTable();
        foreach (var (property, name, mapping) in columns)
        {
            var type = mapping.Converter?.ProviderClrType ?? property.ClrType;
            type = Nullable.GetUnderlyingType(type) ?? type;
            table.Columns.Add(name, type == typeof(DateOnly) ? typeof(DateTime) : type);
        }

        foreach (var row in rows)
        {
            table.Rows.Add([.. columns.Select(column => ValueOf(column.Property, column.Mapping, row))]);
        }

        return table;

        object ValueOf(IProperty property, RelationalTypeMapping mapping, EntityEntry row)
        {
            var value = property.Name switch
            {
                nameof(ITenantOwned.TenantId) => tenantId,
                nameof(IHasStandardColumns.CreatedAtUtc) when row.Entity is IHasStandardColumns => writtenAtUtc,
                nameof(IHasStandardColumns.UpdatedAtUtc) when row.Entity is IHasStandardColumns => writtenAtUtc,
                _ => row.CurrentValues[property],
            };
            value = value is null || mapping.Converter is null ? value : mapping.Converter.ConvertToProvider(value);
            return value switch
            {
                null => DBNull.Value,
                DateOnly date => date.ToDateTime(TimeOnly.MinValue),
                _ => value,
            };
        }
    }
}
