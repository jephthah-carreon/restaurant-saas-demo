using Demo.Data;
using Demo.Data.Connections;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Sql;

[Collection(SqlServerCollectionDefinition.Name)]
public sealed class MissingDatabaseMigrationTests(SqlServerFixture sql)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Migrating_creates_a_missing_database_through_the_connection_factory(bool migrateAsync)
    {
        var database = $"Missing_{Guid.NewGuid():N}";
        var connectionString = new SqlConnectionStringBuilder(sql.ConnectionString) { InitialCatalog = database }.ConnectionString;
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            await using var services = Services(connectionString);
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            if (migrateAsync)
            {
                await db.Database.MigrateAsync(cancellationToken);
            }
            else
            {
                db.Database.Migrate();
            }

            (await db.Database.GetAppliedMigrationsAsync(cancellationToken))
                .ShouldBe(db.Database.GetMigrations());
            services.GetRequiredService<RecordingConnectionFactory>().MasterKeys.ShouldContain(DatabaseKeys.Main);
        }
        finally
        {
            await DropIfExistsAsync(database);
        }
    }

    private static ServiceProvider Services(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:Demo", connectionString)])
            .Build());
        RecordingConnectionFactory.Register(services);
        services.AddDemoData();
        return services.BuildServiceProvider();
    }

    private async Task DropIfExistsAsync(string database)
    {
        SqlConnection.ClearAllPools();
        await using var connection = await sql.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"IF DB_ID(N'{database}') IS NOT NULL DROP DATABASE [{database}]";
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }
}
