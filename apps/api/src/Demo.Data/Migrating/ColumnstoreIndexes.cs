using Microsoft.EntityFrameworkCore.Migrations;

namespace Demo.Data.Migrating;

public static class ColumnstoreIndexes
{
    internal const string Annotation = "Demo:Columnstore";

    /// <summary>
    /// Adds a nonclustered columnstore index, online where the edition supports it. EF Core has no model for these, so the
    /// migration is the only place that names one.
    /// </summary>
    public static void CreateColumnstoreIndex(this MigrationBuilder migrationBuilder, string name, string schema, string table, string[] columns) =>
        migrationBuilder.CreateIndex(name, table, columns, schema)
            .Annotation(Annotation, true)
            .Annotation(EditionAwareMigrationsSqlGenerator.OnlineAnnotation, true);
}
