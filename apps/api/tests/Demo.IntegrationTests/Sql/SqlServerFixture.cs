using System.Text.RegularExpressions;
using Demo.Data;
using Demo.IntegrationTests.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Respawn;
using Testcontainers.MsSql;

namespace Demo.IntegrationTests.Sql;

/// <summary>
/// SQL Server Express in a container, on the image <c>docker-compose.yml</c> runs, with the migrations applied and an
/// API host connected to it.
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

        ConnectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = DatabaseName,
        }.ConnectionString;

        await using (var services = CreateServices(TimeProvider.System))
        await using (var scope = services.CreateAsyncScope())
        {
            // Synchronous, like the migration bundle: MigrateAsync fails to create a missing database over a factory connection.
            scope.ServiceProvider.GetRequiredService<DemoDbContext>().Database.Migrate();
        }

        await using var connection = await OpenAsync();
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            TablesToIgnore = ["__EFMigrationsHistory"],
        });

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

    /// <summary>
    /// The data services the API and worker register, on this database, with the given time and any overrides
    /// registered first.
    /// </summary>
    public ServiceProvider CreateServices(TimeProvider timeProvider, Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:Demo", ConnectionString)])
            .Build());
        services.AddSingleton(timeProvider);
        configure?.Invoke(services);
        services.AddDemoData();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public async Task ResetAsync()
    {
        await using var connection = await OpenAsync();
        await _respawner!.ResetAsync(connection);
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
