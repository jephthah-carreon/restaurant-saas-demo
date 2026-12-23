using Demo.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Sql;

[Collection(SqlServerCollectionDefinition.Name)]
public sealed class RowLevelSecurityMigrationTests(SqlServerFixture sql)
{
    private const string PreviousMigration = "20261207114931_AddStore";
    private const string RlsMigration = "20261207174219_AddRowLevelSecurity";

    private const string RlsObjects = """
        SELECT CONCAT(
            (SELECT COUNT(*) FROM sys.security_policies WHERE name = N'TenantIsolation'), ',',
            (SELECT COUNT(*) FROM sys.objects WHERE name = N'TenantAccessPredicate'), ',',
            (SELECT COUNT(*) FROM sys.security_predicates), ',',
            (SELECT COUNT(*) FROM sys.database_principals
                WHERE type = 'R' AND name IN (N'app_tenant_api', N'app_platform_api', N'app_jobs', N'rls_cross_tenant')), ',',
            (SELECT COUNT(*) FROM sys.database_permissions AS permission
                JOIN sys.database_principals AS role ON role.principal_id = permission.grantee_principal_id
                WHERE role.name LIKE N'app[_]%' AND permission.class_desc = N'SCHEMA'))
        """;

    [Fact]
    public async Task Rolling_back_removes_every_rls_object_and_migrating_again_restores_them()
    {
        var database = $"RlsMigration_{Guid.NewGuid():N}";
        var connectionString = new SqlConnectionStringBuilder(sql.ConnectionString) { InitialCatalog = database }.ConnectionString;
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            await using var services = Services(connectionString);
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            var migrator = db.GetService<IMigrator>();

            await migrator.MigrateAsync(cancellationToken: cancellationToken);
            var applied = await RlsObjectsAsync(connectionString);
            await migrator.MigrateAsync(RlsMigration, cancellationToken: cancellationToken);
            var storeOnly = await RlsObjectsAsync(connectionString);
            await migrator.MigrateAsync(PreviousMigration, cancellationToken: cancellationToken);
            var rolledBack = await RlsObjectsAsync(connectionString);
            await migrator.MigrateAsync(cancellationToken: cancellationToken);
            var reapplied = await RlsObjectsAsync(connectionString);

            applied.ShouldBe("1,1,129,4,40");
            storeOnly.ShouldBe("1,1,3,4,40");
            rolledBack.ShouldBe("0,0,0,0,0");
            reapplied.ShouldBe(applied);
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var connection = await sql.OpenAsync();
            await using var command = new SqlCommand($"IF DB_ID(N'{database}') IS NOT NULL DROP DATABASE [{database}]", connection);
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static async Task<string> RlsObjectsAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new SqlCommand(RlsObjects, connection);
        return (string)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private static ServiceProvider Services(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:Demo", connectionString)])
            .Build());
        services.AddDemoData();
        return services.BuildServiceProvider();
    }
}
