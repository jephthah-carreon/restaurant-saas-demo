using System.Data;
using System.Data.Common;
using Demo.Data.Connections;

namespace Demo.Data.Locking;

/// <summary>An <see cref="IAppLock"/> on SQL Server's <c>sp_getapplock</c>, owned by a dedicated session.</summary>
public sealed class SqlAppLock(IDbConnectionFactory connections) : IAppLock
{
    private const int LockTimedOut = -1;

    public async Task<IAsyncDisposable?> TryAcquireAsync(string resource, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);

        var connection = connections.Create(DatabaseKeys.Main);
        try
        {
            await connection.OpenAsync(cancellationToken);

            await using var command = CreateCommand(connection, "sp_getapplock", resource);
            AddParameter(command, "@LockMode", "Exclusive");
            AddParameter(command, "@LockTimeout", 0);
            var result = AddParameter(command, "@Result", null);
            result.DbType = DbType.Int32;
            result.Direction = ParameterDirection.ReturnValue;
            await command.ExecuteNonQueryAsync(cancellationToken);

            var status = (int)result.Value!;
            if (status >= 0)
            {
                return new Handle(connection, resource);
            }

            await connection.DisposeAsync();
            return status == LockTimedOut
                ? null
                : throw new InvalidOperationException($"sp_getapplock failed for '{resource}' with status {status}.");
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static DbCommand CreateCommand(DbConnection connection, string procedure, string resource)
    {
        var command = connection.CreateCommand();
        command.CommandText = procedure;
        command.CommandType = CommandType.StoredProcedure;
        AddParameter(command, "@Resource", resource);
        AddParameter(command, "@LockOwner", "Session");
        return command;
    }

    private static DbParameter AddParameter(DbCommand command, string name, object? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
        return parameter;
    }

    private sealed class Handle(DbConnection connection, string resource) : IAsyncDisposable
    {
        private int _disposed;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
            {
                return;
            }

            await using (connection)
            {
                await using var command = CreateCommand(connection, "sp_releaseapplock", resource);
                await command.ExecuteNonQueryAsync();
            }
        }
    }
}
