using Demo.Data;
using Demo.IntegrationTests.Sql;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Menus;

[Collection(SqlServerCollectionDefinition.Name)]
public sealed class MenuMigrationTests(SqlServerFixture sql)
{
    private const string PreviousMigration = "20261225010000_PaymentSettings";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Tenants_that_exist_already_get_a_main_menu_and_tax_categories()
    {
        var database = $"MenuMigration_{Guid.NewGuid():N}";
        var connectionString = new SqlConnectionStringBuilder(sql.ConnectionStringFor(DbLogin.Migrator)) { InitialCatalog = database }.ConnectionString;

        try
        {
            await sql.ProvisionAsync(database);
            await using var services = new ServiceCollection()
                .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                    .AddInMemoryCollection([new("ConnectionStrings:Demo", connectionString)])
                    .Build())
                .AddDemoData()
                .BuildServiceProvider();
            await using var scope = services.CreateAsyncScope();
            var migrator = scope.ServiceProvider.GetRequiredService<DemoDbContext>().GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration, cancellationToken: Ct);
            await RunAsync(connectionString, """
                INSERT INTO platform.Tenant (Id, Slug, Name, Market, Currency, TimeZone, Status, IsSeeded, CreatedAtUtc, UpdatedAtUtc)
                VALUES (NEWID(), 'before', 'Before', 'US', 'USD', 'UTC', 'Active', 0, SYSUTCDATETIME(), SYSUTCDATETIME())
                """);

            await migrator.MigrateAsync(cancellationToken: Ct);

            (await RunAsync(connectionString, "SELECT STRING_AGG(Name, ',') FROM app.Menu")).ShouldBe("Main");
            (await RunAsync(connectionString, "SELECT STRING_AGG(Kind, ',') WITHIN GROUP (ORDER BY Kind) FROM app.TaxCategory"))
                .ShouldBe("NonTaxable,PreparedFood,SoftDrink");
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var connection = await sql.OpenAsync();
            await using var command = new SqlCommand($"IF DB_ID(N'{database}') IS NOT NULL DROP DATABASE [{database}]", connection);
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static async Task<object?> RunAsync(string connectionString, string query)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand(query, connection);
        return await command.ExecuteScalarAsync(Ct);
    }
}
