using System.Text.RegularExpressions;
using Demo.IntegrationTests.Hosting;
using Microsoft.Data.SqlClient;
using Respawn;
using Testcontainers.MsSql;

namespace Demo.IntegrationTests.Sql;

/// <summary>
/// SQL Server Express in a container, on the image <c>docker-compose.yml</c> runs, with an API host connected to it.
/// </summary>
public sealed partial class SqlServerFixture : IAsyncLifetime
{
    private const string DatabaseName = "DemoTests";

    private readonly MsSqlContainer _container = new MsSqlBuilder(ComposeSqlServerImage())
        .WithEnvironment("MSSQL_PID", "Express")
        .WithPassword($"{Guid.NewGuid():N}aA1!")
        .Build();

    private Respawner? _respawner;

    public string ConnectionString { get; private set; } = string.Empty;

    public ApiFactory Api { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync(TestContext.Current.CancellationToken);

        await using (var master = new SqlConnection(_container.GetConnectionString()))
        {
            await master.OpenAsync(TestContext.Current.CancellationToken);
            await ExecuteAsync(master, $"CREATE DATABASE [{DatabaseName}]");
        }

        ConnectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = DatabaseName,
        }.ConnectionString;

        await using var connection = await OpenAsync();
        await ExecuteAsync(connection, "CREATE TABLE dbo.RespawnProbe (Id int IDENTITY PRIMARY KEY, Note nvarchar(50) NOT NULL)");
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions { DbAdapter = DbAdapter.SqlServer });

        Api = new ApiFactory(ConnectionString);
    }

    public async ValueTask DisposeAsync()
    {
        if (Api is not null)
        {
            await Api.DisposeAsync();
        }

        await _container.DisposeAsync();
    }

    public async Task<SqlConnection> OpenAsync()
    {
        var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    public async Task ResetAsync()
    {
        await using var connection = await OpenAsync();
        await _respawner!.ResetAsync(connection);
    }

    private static async Task ExecuteAsync(SqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static string ComposeSqlServerImage()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var compose = Path.Combine(directory.FullName, "docker-compose.yml");
            if (File.Exists(compose))
            {
                return SqlServerImage().Match(File.ReadAllText(compose)) is { Success: true } match
                    ? match.Groups["digest"].Success
                        ? $"{match.Groups["repository"].Value}@{match.Groups["digest"].Value}"
                        : $"{match.Groups["repository"].Value}:{match.Groups["tag"].Value}"
                    : throw new InvalidOperationException("docker-compose.yml has no SQL Server image.");
            }
        }

        throw new InvalidOperationException("docker-compose.yml was not found above the test output directory.");
    }

    [GeneratedRegex(
        @"^\s*image:\s*(?<repository>mcr\.microsoft\.com/mssql/server):(?<tag>[^\s@]+)(@(?<digest>sha256:[0-9a-f]{64}))?\s*$",
        RegexOptions.Multiline)]
    private static partial Regex SqlServerImage();
}
