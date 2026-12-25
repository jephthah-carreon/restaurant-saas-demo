using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Demo.Data.Connections;

/// <summary>
/// Points a connection at the database the catalog has for the scope's tenant, just before EF Core opens it (D6.2). The
/// factory makes every connection for the main database, because a scope may read hosts there before it has a tenant.
/// The platform login always stays in the main database. A tenant the catalog doesn't have is new, and new tenants are
/// made in the main database.
/// </summary>
internal sealed class TenantDatabaseInterceptor(IDbConnectionFactory connections, ITenantCatalog catalog, DatabaseLoginContext login) : DbConnectionInterceptor
{
    public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        if (TenantOf(eventData) is { } tenantId)
        {
            Route(connection, catalog.GetPlacementAsync(tenantId, CancellationToken.None).GetAwaiter().GetResult());
        }

        return result;
    }

    public override async ValueTask<InterceptionResult> ConnectionOpeningAsync(
        DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        if (TenantOf(eventData) is { } tenantId)
        {
            Route(connection, await catalog.GetPlacementAsync(tenantId, cancellationToken));
        }

        return result;
    }

    private Guid? TenantOf(ConnectionEventData eventData) =>
        login.Login == DatabaseLogin.App && eventData.Context is DemoDbContext db ? db.ScopeTenantId : null;

    private void Route(DbConnection connection, TenantPlacementInfo? placement)
    {
        if (placement is not null && placement.DatabaseKey != DatabaseKeys.Main)
        {
            connection.ConnectionString = connections.ConnectionString(placement.DatabaseKey);
        }
    }
}
