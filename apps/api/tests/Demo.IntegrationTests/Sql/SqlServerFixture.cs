using System.Text.RegularExpressions;
using Demo.Data;
using Demo.IntegrationTests.Hosting;
using Demo.Platform.Audit;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Respawn;
using Testcontainers.MsSql;

namespace Demo.IntegrationTests.Sql;

/// <summary>
/// SQL Server Express in a container, on the image <c>docker-compose.yml</c> runs, provisioned by <c>db/provision.sql</c>
/// with the four logins, migrated as the migrations login, and with an API host connected as the tenant API login.
/// <see cref="ConnectionString"/> is <c>sa</c>, for checks on the schema and the server only: under row-level security
/// <c>sa</c> sees no tenant rows.
/// </summary>
public sealed partial class SqlServerFixture : IAsyncLifetime
{
    private const string DatabaseName = "DemoTests";
    private const string PerformanceDatabaseName = "DemoTestsPerformance";

    private static readonly Dictionary<DbLogin, string> _loginNames = new()
    {
        [DbLogin.TenantApi] = "demo_tenant_api",
        [DbLogin.PlatformApi] = "demo_platform_api",
        [DbLogin.Jobs] = "demo_jobs",
        [DbLogin.Migrator] = "demo_migrator",
    };

    private readonly MsSqlContainer _container = new MsSqlBuilder(ComposeSqlServerImage())
        .WithEnvironment("MSSQL_PID", "Express")
        .WithPassword(NewPassword())
        .Build();

    private readonly Dictionary<DbLogin, string> _passwords = Enum.GetValues<DbLogin>().ToDictionary(login => login, _ => NewPassword());

    private Respawner? _respawner;
    private SqlServerFixture? _performance;

    public SqlServerFixture()
    {
    }

    /// <summary>Another database on the server of <paramref name="main"/>, with the same logins.</summary>
    private SqlServerFixture(SqlServerFixture main, string database)
    {
        (_container, _passwords) = (main._container, main._passwords);
        ConnectionString = new SqlConnectionStringBuilder(main.ConnectionString) { InitialCatalog = database }.ConnectionString;
        Api = main.Api;
    }

    /// <summary>The <c>sa</c> connection to the test database.</summary>
    public string ConnectionString { get; private set; } = string.Empty;

    public ApiFactory Api { get; private set; } = null!;

    public static string LoginName(DbLogin login) => _loginNames[login];

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync(TestContext.Current.CancellationToken);

        ConnectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = DatabaseName,
        }.ConnectionString;

        await ProvisionAsync();
        await MigrateAsync();

        Api = new ApiFactory(ConnectionStringFor(DbLogin.TenantApi), ConnectionStringFor(DbLogin.PlatformApi));
    }

    public async ValueTask DisposeAsync()
    {
        if (Api is not null)
        {
            await Api.DisposeAsync();
        }

        await _container.DisposeAsync();
    }

    /// <summary>
    /// The performance restaurant's database, made and migrated the first time a test asks. Every helper that takes a
    /// fixture works on it. Resetting the main database leaves it alone; its own reset empties it.
    /// </summary>
    public async Task<SqlServerFixture> PerformanceAsync()
    {
        if (_performance is null)
        {
            await ProvisionAsync(PerformanceDatabaseName);
            var performance = new SqlServerFixture(this, PerformanceDatabaseName);
            await performance.MigrateAsync();
            _performance = performance;
        }

        return _performance;
    }

    private async Task MigrateAsync()
    {
        await using var services = CreateServices(TimeProvider.System, login: DbLogin.Migrator);
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DemoDbContext>().Database.MigrateAsync(TestContext.Current.CancellationToken);

        await using var connection = await OpenAsync();
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            TablesToIgnore = ["__EFMigrationsHistory", new Respawn.Graph.Table("platform", "Plan"), new Respawn.Graph.Table("platform", "PaymentAccount"), new Respawn.Graph.Table("platform", "DemoSlot")],
        });
    }

    public string ConnectionStringFor(DbLogin login) => new SqlConnectionStringBuilder(ConnectionString)
    {
        UserID = _loginNames[login],
        Password = _passwords[login],
    }.ConnectionString;

    /// <summary>An open <c>sa</c> connection to the test database.</summary>
    public Task<SqlConnection> OpenAsync() => OpenAsync(ConnectionString);

    public Task<SqlConnection> OpenAsync(DbLogin login) => OpenAsync(ConnectionStringFor(login));

    /// <summary>
    /// The data services the API and worker register, on this database as <paramref name="login"/>, with the given time
    /// and any overrides registered first.
    /// </summary>
    public ServiceProvider CreateServices(
        TimeProvider timeProvider, Action<IServiceCollection>? configure = null, DbLogin login = DbLogin.TenantApi)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:Demo", ConnectionStringFor(login)), .. TestSigningKeys.Settings])
            .Build());
        services.AddSingleton(timeProvider);
        configure?.Invoke(services);
        services.TryAddScoped(_ => SeedingAudit());
        services.AddDemoData();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    /// <summary>
    /// The audit context test services start with, as a seed script would have: the rows they write are audited as system
    /// work. A test of the fail-closed rule registers its own, empty <see cref="AuditContextHolder"/>.
    /// </summary>
    public static AuditContextHolder SeedingAudit()
    {
        var holder = new AuditContextHolder();
        holder.Use(AuditContext.System("integration-test seed"));
        return holder;
    }

    /// <summary>Deletes every row. The policy is off while Respawn runs as <c>sa</c>, which it would otherwise hide rows from.</summary>
    public async Task ResetAsync()
    {
        await using var connection = await OpenAsync();
        await ExecuteAsync(connection, "ALTER SECURITY POLICY platform.TenantIsolation WITH (STATE = OFF);");
        try
        {
            await ExecuteAsync(connection, "UPDATE platform.DemoSlot SET TenantId = NULL, ClaimedAtUtc = NULL, LastUsedAtUtc = NULL, ReleasedAtUtc = NULL;");
            await _respawner!.ResetAsync(connection);
        }
        finally
        {
            await ExecuteAsync(connection, "ALTER SECURITY POLICY platform.TenantIsolation WITH (STATE = ON);");
        }
    }

    private static async Task<SqlConnection> OpenAsync(string connectionString)
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    private static async Task ExecuteAsync(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Runs <c>db/provision.sql</c> as sqlcmd would, with its variables set as the Compose service sets them.</summary>
    public async Task ProvisionAsync(string database = DatabaseName)
    {
        var variables = new Dictionary<string, string>
        {
            ["DEMO_DATABASE"] = database,
            ["DEMO_TENANT_API_PASSWORD"] = _passwords[DbLogin.TenantApi],
            ["DEMO_PLATFORM_API_PASSWORD"] = _passwords[DbLogin.PlatformApi],
            ["DEMO_JOBS_PASSWORD"] = _passwords[DbLogin.Jobs],
            ["DEMO_MIGRATOR_PASSWORD"] = _passwords[DbLogin.Migrator],
        };
        var script = ScriptVariable().Replace(
            await File.ReadAllTextAsync(RepositoryFile("db/provision.sql"), TestContext.Current.CancellationToken),
            match => variables[match.Groups["name"].Value]);

        await using var connection = await OpenAsync(new SqlConnectionStringBuilder(ConnectionString) { InitialCatalog = "master" }.ConnectionString);
        foreach (var batch in BatchSeparator().Split(script).Where(batch => !string.IsNullOrWhiteSpace(batch)))
        {
            await ExecuteAsync(connection, batch);
        }
    }

    private static string NewPassword() => $"{Guid.NewGuid():N}aA1!";

    internal static string RepositoryFile(string relativePath)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new InvalidOperationException($"{relativePath} was not found above the test output directory.");
    }

    private static string ComposeSqlServerImage() =>
        SqlServerImage().Match(File.ReadAllText(RepositoryFile("docker-compose.yml"))) is { Success: true } match
            ? match.Groups["digest"].Success
                ? $"{match.Groups["repository"].Value}@{match.Groups["digest"].Value}"
                : $"{match.Groups["repository"].Value}:{match.Groups["tag"].Value}"
            : throw new InvalidOperationException("docker-compose.yml has no SQL Server image.");

    [GeneratedRegex(
        @"^\s*image:\s*(?<repository>mcr\.microsoft\.com/mssql/server):(?<tag>[^\s@]+)(@(?<digest>sha256:[0-9a-f]{64}))?\s*$",
        RegexOptions.Multiline)]
    private static partial Regex SqlServerImage();

    [GeneratedRegex(@"\$\((?<name>[A-Z_]+)\)")]
    private static partial Regex ScriptVariable();

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex BatchSeparator();
}
