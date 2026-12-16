using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Demo.Data.Connections;

/// <summary>
/// Hands EF Core a new connection from the factory each time a context needs one, so contexts never share a connection,
/// whether they come from a scope, a context factory or a pool. The connection to <c>master</c> that EF builds to create
/// or drop the database comes from the factory too: EF would otherwise copy the context connection's string, and
/// SqlClient drops the password from that string once an async open has failed, as it does when the database is missing.
/// The scope's login is read when the connection is made, so host resolution can choose it before the first query.
/// </summary>
internal sealed class FactoryConnectionInterceptor(IDbConnectionFactory connections, DatabaseLoginContext? login = null) : DbConnectionInterceptor
{
    public override InterceptionResult<DbConnection> ConnectionCreating(
        ConnectionCreatingEventData eventData, InterceptionResult<DbConnection> result) =>
        eventData.ConnectionString switch
        {
            null => InterceptionResult<DbConnection>.SuppressWithResult(connections.Create(DatabaseKeys.Main, login?.Login ?? DatabaseLogin.App)),
            var connectionString when IsMaster(connectionString) =>
                InterceptionResult<DbConnection>.SuppressWithResult(connections.CreateMaster(DatabaseKeys.Main)),
            _ => result,
        };

    private static bool IsMaster(string connectionString) =>
        string.Equals(new SqlConnectionStringBuilder(connectionString).InitialCatalog, "master", StringComparison.OrdinalIgnoreCase);
}
