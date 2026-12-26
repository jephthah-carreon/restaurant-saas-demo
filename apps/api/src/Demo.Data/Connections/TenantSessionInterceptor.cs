using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Demo.Data.Connections;

/// <summary>
/// Puts the scope's tenant in <c>SESSION_CONTEXT('TenantId')</c> each time EF Core opens a connection, read-only, so the
/// row-level security policy sees it and nothing later on that connection can change it. A pooled connection is reset
/// before it is reused, which clears the value. With no tenant set nothing is written, and the policy returns no rows.
/// </summary>
internal sealed class TenantSessionInterceptor : DbConnectionInterceptor
{
    public const string Key = "TenantId";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        if (TenantOf(eventData) is { } tenantId)
        {
            using var command = SetTenantCommand(connection, tenantId);
            try
            {
                command.ExecuteNonQuery();
            }
            catch
            {
                connection.Close();
                throw;
            }
        }
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        if (TenantOf(eventData) is { } tenantId)
        {
            await using var command = SetTenantCommand(connection, tenantId);
            try
            {
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
            catch
            {
                // Left open, the scope's next query would use it without a tenant.
                await connection.CloseAsync();
                throw;
            }
        }
    }

    private static Guid? TenantOf(ConnectionEndEventData eventData) =>
        eventData.Context is DemoDbContext db ? db.ScopeTenantId : null;

    private static DbCommand SetTenantCommand(DbConnection connection, Guid tenantId)
    {
        var command = connection.CreateCommand();
        command.CommandText = "EXEC sys.sp_set_session_context @key = @key, @value = @value, @read_only = 1;";

        var key = command.CreateParameter();
        key.ParameterName = "@key";
        key.DbType = DbType.String;
        key.Value = Key;
        command.Parameters.Add(key);

        var value = command.CreateParameter();
        value.ParameterName = "@value";
        value.DbType = DbType.Guid;
        value.Value = tenantId;
        command.Parameters.Add(value);

        return command;
    }
}
