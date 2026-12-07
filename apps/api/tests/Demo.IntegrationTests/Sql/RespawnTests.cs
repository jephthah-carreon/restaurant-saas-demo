using Microsoft.Data.SqlClient;

namespace Demo.IntegrationTests.Sql;

/// <summary>Each test inserts one row and expects exactly one, which holds only if the database is reset in between.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class RespawnTests(SqlServerFixture sql) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public Task First_test_sees_only_its_own_row() => InsertAndCountAsync("first");

    [Fact]
    public Task Second_test_sees_only_its_own_row() => InsertAndCountAsync("second");

    private async Task InsertAndCountAsync(string note)
    {
        await using var connection = await sql.OpenAsync();
        await ExecuteAsync(connection, "INSERT INTO dbo.RespawnProbe (Note) VALUES (@note)", note);

        var count = (int?)await ScalarAsync(connection, "SELECT COUNT(*) FROM dbo.RespawnProbe");

        count.ShouldBe(1);
    }

    private static async Task ExecuteAsync(SqlConnection connection, string sql, string note)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("@note", note);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<object?> ScalarAsync(SqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }
}
