using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Demo.Data.Connections;

/// <summary>Maps a database key to its connection string under <c>ConnectionStrings</c>.</summary>
public sealed class SqlConnectionFactory(IConfiguration configuration) : IDbConnectionFactory
{
    public DbConnection Create(string databaseKey, DatabaseLogin login = DatabaseLogin.App) =>
        new SqlConnection(ConnectionString(databaseKey, login));

    public DbConnection CreateMaster(string databaseKey)
    {
        var builder = new SqlConnectionStringBuilder(ConnectionString(databaseKey)) { InitialCatalog = "master" };
        builder.Remove("AttachDBFilename");
        return new SqlConnection(builder.ConnectionString);
    }

    public async Task<DbConnection> OpenAsync(string databaseKey, CancellationToken cancellationToken, DatabaseLogin login = DatabaseLogin.App)
    {
        var connection = Create(databaseKey, login);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public string ConnectionString(string databaseKey, DatabaseLogin login = DatabaseLogin.App)
    {
        var name = DatabaseKeys.ConnectionStringName(databaseKey, login);
        return configuration.GetConnectionString(name)
            ?? throw new InvalidOperationException($"ConnectionStrings:{name} is not set.");
    }
}
