using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Demo.Data.Connections;

/// <summary>
/// Hands EF Core a new connection from the factory each time a context needs one, so contexts never share a connection,
/// whether they come from a scope, a context factory or a pool. A connection EF builds from its own connection string,
/// such as the one to <c>master</c> that creates a missing database, is left to EF.
/// </summary>
internal sealed class FactoryConnectionInterceptor(IDbConnectionFactory connections) : DbConnectionInterceptor
{
    public override InterceptionResult<DbConnection> ConnectionCreating(
        ConnectionCreatingEventData eventData, InterceptionResult<DbConnection> result) =>
        eventData.ConnectionString is null
            ? InterceptionResult<DbConnection>.SuppressWithResult(connections.Create(DatabaseKeys.Main))
            : result;
}
