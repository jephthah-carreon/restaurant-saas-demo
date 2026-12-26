using System.Collections.Concurrent;
using System.Data.Common;
using Demo.Data.Connections;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Sql;

/// <summary>The real connection factory, recording each connection it hands out.</summary>
internal sealed class RecordingConnectionFactory(IDbConnectionFactory inner) : IDbConnectionFactory
{
    private readonly ConcurrentQueue<(string Key, DbConnection Connection)> _calls = new();

    public IReadOnlyList<string> Keys => [.. _calls.Select(call => call.Key)];

    public IReadOnlyList<DbConnection> Created => [.. _calls.Select(call => call.Connection)];

    private readonly ConcurrentQueue<string> _masterKeys = new();

    public IReadOnlyList<string> MasterKeys => [.. _masterKeys];

    public static void Register(IServiceCollection services) => services
        .AddSingleton(provider => new RecordingConnectionFactory(
            new SqlConnectionFactory(provider.GetRequiredService<IConfiguration>())))
        .AddSingleton<IDbConnectionFactory>(provider => provider.GetRequiredService<RecordingConnectionFactory>());

    public DbConnection Create(string databaseKey, DatabaseLogin login = DatabaseLogin.App) =>
        Record(databaseKey, inner.Create(databaseKey, login));

    public string ConnectionString(string databaseKey, DatabaseLogin login = DatabaseLogin.App) => inner.ConnectionString(databaseKey, login);

    public DbConnection CreateMaster(string databaseKey)
    {
        _masterKeys.Enqueue(databaseKey);
        return inner.CreateMaster(databaseKey);
    }

    public async Task<DbConnection> OpenAsync(string databaseKey, CancellationToken cancellationToken, DatabaseLogin login = DatabaseLogin.App) =>
        Record(databaseKey, await inner.OpenAsync(databaseKey, cancellationToken, login));

    private DbConnection Record(string databaseKey, DbConnection connection)
    {
        _calls.Enqueue((databaseKey, connection));
        return connection;
    }
}
