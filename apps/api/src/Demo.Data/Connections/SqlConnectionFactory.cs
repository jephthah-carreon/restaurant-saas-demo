using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Demo.Data.Connections;

/// <summary>Maps a database key to its connection string under <c>ConnectionStrings</c>.</summary>
public sealed class SqlConnectionFactory(IConfiguration configuration) : IDbConnectionFactory
{
    public DbConnection Create(string databaseKey)
    {
        var name = DatabaseKeys.ConnectionStringName(databaseKey);
        var connectionString = configuration.GetConnectionString(name)
            ?? throw new InvalidOperationException($"ConnectionStrings:{name} is not set.");

        return new SqlConnection(connectionString);
    }

    public async Task<DbConnection> OpenAsync(string databaseKey, CancellationToken cancellationToken)
    {
        var connection = Create(databaseKey);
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
}
