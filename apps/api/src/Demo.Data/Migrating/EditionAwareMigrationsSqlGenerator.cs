using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Update;

namespace Demo.Data.Migrating;

/// <summary>
/// Builds an index marked <c>IsCreatedOnline()</c> online where the edition supports it (Enterprise or Developer, Azure SQL
/// Database, Managed Instance) and the plain way elsewhere (Express). The edition is checked when the migration runs, inside
/// its transaction. Resumable builds aren't used: SQL Server refuses them inside a transaction.
/// </summary>
internal sealed class EditionAwareMigrationsSqlGenerator(
    MigrationsSqlGeneratorDependencies dependencies, ICommandBatchPreparer commandBatchPreparer)
    : SqlServerMigrationsSqlGenerator(dependencies, commandBatchPreparer)
{
    internal const string OnlineAnnotation = "SqlServer:Online";

    protected override void Generate(
        CreateIndexOperation operation, IModel? model, MigrationCommandListBuilder builder, bool terminate = true)
    {
        if (operation[OnlineAnnotation] is not true)
        {
            base.Generate(operation, model, builder, terminate);
            return;
        }

        var online = Statement(operation, model);
        operation.RemoveAnnotation(OnlineAnnotation);
        string plain;
        try
        {
            plain = Statement(operation, model);
        }
        finally
        {
            operation[OnlineAnnotation] = true;
        }

        builder
            .AppendLine("IF CAST(SERVERPROPERTY('EngineEdition') AS int) IN (3, 5, 8)")
            .IncrementIndent()
            .AppendLine($"EXEC(N'{Escape(online)}')")
            .DecrementIndent()
            .AppendLine("ELSE")
            .IncrementIndent()
            .Append($"EXEC(N'{Escape(plain)}')")
            .DecrementIndent();

        if (terminate)
        {
            builder.AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
            EndStatement(builder);
        }
    }

    private string Statement(CreateIndexOperation operation, IModel? model)
    {
        var builder = new MigrationCommandListBuilder(Dependencies);
        base.Generate(operation, model, builder, terminate: false);
        builder.EndCommand();
        var sql = builder.GetCommandList().Single().CommandText.TrimEnd();
        if (operation[ColumnstoreIndexes.Annotation] is not true)
        {
            return sql;
        }

        const string Create = "CREATE INDEX";
        return sql.StartsWith(Create, StringComparison.Ordinal)
            ? $"CREATE NONCLUSTERED COLUMNSTORE INDEX{sql[Create.Length..]}"
            : throw new InvalidOperationException($"A columnstore index can't be unique or clustered: {operation.Name}.");
    }

    private static string Escape(string sql) => sql.Replace("'", "''", StringComparison.Ordinal);
}
