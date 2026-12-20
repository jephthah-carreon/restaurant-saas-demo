using Demo.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Sql;

[Collection(SqlServerCollectionDefinition.Name)]
public sealed class StoreTaxMarketMigrationTests(SqlServerFixture sql)
{
    private const string PreviousMigration = "20261218040000_EndUserSessions";

    [Fact]
    public async Task Existing_stores_take_their_tenants_market()
    {
        var database = $"StoreTaxMarket_{Guid.NewGuid():N}";
        var connectionString = new SqlConnectionStringBuilder(sql.ConnectionStringFor(DbLogin.Migrator)) { InitialCatalog = database }.ConnectionString;
        var cancellationToken = TestContext.Current.CancellationToken;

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
            await migrator.MigrateAsync(PreviousMigration, cancellationToken: cancellationToken);
            await AddTenantWithStoreAsync(connectionString, "us-tenant", "US", "USD");
            await AddTenantWithStoreAsync(connectionString, "au-tenant", "AU", "AUD");

            await migrator.MigrateAsync(cancellationToken: cancellationToken);

            (await MarketAsync(connectionString, "us-tenant")).ShouldBe("US");
            (await MarketAsync(connectionString, "au-tenant")).ShouldBe("AU");
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var connection = await sql.OpenAsync();
            await using var command = new SqlCommand($"IF DB_ID(N'{database}') IS NOT NULL DROP DATABASE [{database}]", connection);
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static Task<object?> AddTenantWithStoreAsync(string connectionString, string slug, string market, string currency) =>
        RunAsync(connectionString, $"""
            DECLARE @id uniqueidentifier = NEWID();
            EXEC sys.sp_set_session_context @key = N'TenantId', @value = @id;
            INSERT INTO platform.Tenant (Id, Slug, Name, Market, Currency, TimeZone, Status, IsSeeded, CreatedAtUtc, UpdatedAtUtc)
            VALUES (@id, '{slug}', '{slug}', '{market}', '{currency}', 'UTC', 'Active', 0, SYSUTCDATETIME(), SYSUTCDATETIME());
            INSERT INTO app.Store (Id, TenantId, Slug, Name, TimeZone, CloseoutHour, Status, CreatedAtUtc, UpdatedAtUtc)
            VALUES (NEWID(), @id, 'main', 'Main', 'UTC', 4, 'Active', SYSUTCDATETIME(), SYSUTCDATETIME());
            """);

    private static async Task<string?> MarketAsync(string connectionString, string slug) => (string?)await RunAsync(connectionString, $"""
        DECLARE @id uniqueidentifier = (SELECT Id FROM platform.Tenant WHERE Slug = '{slug}');
        EXEC sys.sp_set_session_context @key = N'TenantId', @value = @id;
        SELECT TaxMarket FROM app.Store WHERE TenantId = @id;
        """);

    private static async Task<object?> RunAsync(string connectionString, string query)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new SqlCommand(query, connection);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }
}
