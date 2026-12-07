using System.Net;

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
    public async Task Ready_is_healthy_when_the_api_queries_sql_server()
    {
        var response = await sql.Api.CreateClient().GetAsync("/health/ready", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe("Healthy");
    }
}
