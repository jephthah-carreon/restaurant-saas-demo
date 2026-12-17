using Demo.Data;
using Microsoft.Data.SqlClient;

namespace Demo.IntegrationTests.Sql;

/// <summary>Each test inserts one row and expects exactly one, which holds only if the database is reset in between.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class RespawnTests(SqlServerFixture sql) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public Task First_test_sees_only_its_own_row() => InsertAndCountAsync("respawn-first");

    [Fact]
    public Task Second_test_sees_only_its_own_row() => InsertAndCountAsync("respawn-second");

    [Fact]
    public async Task Reset_keeps_the_migration_history()
    {
        await using var connection = await sql.OpenAsync();

        var applied = (int?)await ScalarAsync(connection, "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory");

        applied.ShouldNotBeNull().ShouldBeGreaterThan(0);
    }

    private async Task InsertAndCountAsync(string slug)
    {
        await using var connection = await sql.OpenAsync();
        await using (var insert = connection.CreateCommand())
        {
            insert.CommandText = """
                INSERT INTO platform.Tenant (Id, Slug, Name, Market, Currency, TimeZone, Status, IsSeeded, CreatedAtUtc, UpdatedAtUtc)
                VALUES (@id, @slug, N'Respawn probe', 'US', 'USD', 'UTC', 'Active', 0, SYSUTCDATETIME(), SYSUTCDATETIME())
                """;
            insert.Parameters.AddWithValue("@id", SequentialIds.New());
            insert.Parameters.AddWithValue("@slug", slug);
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var count = (int?)await ScalarAsync(connection, "SELECT COUNT(*) FROM platform.Tenant");

        count.ShouldBe(1);
    }

    private static async Task<object?> ScalarAsync(SqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }
}
