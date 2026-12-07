using Demo.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Sql;

[Collection(SqlServerCollectionDefinition.Name)]
public sealed class EditionAwareIndexTests(SqlServerFixture sql)
{
    private const string IndexName = "IX_Tenant_Name_Online";

    [Fact]
    public async Task An_index_marked_online_builds_inside_a_transaction_on_express()
    {
        var createIndex = await GenerateOnlineIndexAsync();
        await using var connection = await sql.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);

        await using (var create = new SqlCommand(createIndex, connection, transaction))
        {
            await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await using var count = new SqlCommand($"SELECT COUNT(*) FROM sys.indexes WHERE name = '{IndexName}'", connection, transaction);
        var indexes = (int)(await count.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        await transaction.RollbackAsync(TestContext.Current.CancellationToken);

        indexes.ShouldBe(1);
    }

    private async Task<string> GenerateOnlineIndexAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var operation = new CreateIndexOperation { Name = IndexName, Schema = "platform", Table = "Tenant", Columns = ["Name"] };
        operation["SqlServer:Online"] = true;
        return db.GetService<IMigrationsSqlGenerator>().Generate([operation], db.Model).Single().CommandText;
    }
}
