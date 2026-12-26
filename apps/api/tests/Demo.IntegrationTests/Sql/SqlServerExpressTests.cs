using System.Net;
using Microsoft.Data.SqlClient;

namespace Demo.IntegrationTests.Sql;

[Collection(SqlServerCollectionDefinition.Name)]
public sealed class SqlServerExpressTests(SqlServerFixture sql)
{
    [Fact]
    public async Task The_test_server_runs_the_express_edition()
    {
        await using var connection = await sql.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CAST(SERVERPROPERTY('Edition') AS nvarchar(128))";

        var edition = (string?)await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);

        edition.ShouldStartWith("Express Edition");
    }

    [Fact]
    public async Task Reading_never_waits_for_writing()
    {
        await using var connection = await sql.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT is_read_committed_snapshot_on FROM sys.databases WHERE database_id = DB_ID()";

        (await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)).ShouldBe(true);
    }

    [Fact]
    public async Task Ready_is_healthy_when_the_api_queries_sql_server()
    {
        var response = await sql.Api.CreateClient().GetAsync("/health/ready", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe("Healthy");
    }

    [Theory]
    [InlineData("ConnectionStrings:Demo")]
    [InlineData("ConnectionStrings:DemoPlatform")]
    public async Task Ready_is_503_when_a_login_cannot_reach_its_database(string login)
    {
        var missingDatabase = new SqlConnectionStringBuilder(sql.ConnectionString) { InitialCatalog = "Missing" };
        await using var api = sql.Api.WithWebHostBuilder(builder =>
            builder.UseSetting(login, missingDatabase.ConnectionString));

        var response = await api.CreateClient().GetAsync("/health/ready", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }
}
