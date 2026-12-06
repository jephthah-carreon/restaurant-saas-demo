using System.Data;
using Microsoft.Data.SqlClient;

namespace Demo.Data.Locking;

/// <summary>An <see cref="IAppLock"/> on SQL Server's <c>sp_getapplock</c>, owned by a dedicated session.</summary>
public sealed class SqlAppLock(string connectionString) : IAppLock
{
    private const int LockTimedOut = -1;

    public async Task<IAsyncDisposable?> TryAcquireAsync(string resource, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);

        var connection = new SqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);

            await using var command = CreateCommand(connection, "sp_getapplock", resource);
            command.Parameters.AddWithValue("@LockMode", "Exclusive");
            command.Parameters.AddWithValue("@LockTimeout", 0);
            var result = command.Parameters.Add("@Result", SqlDbType.Int);
            result.Direction = ParameterDirection.ReturnValue;
            await command.ExecuteNonQueryAsync(cancellationToken);

            var status = (int)result.Value;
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

    private static SqlCommand CreateCommand(SqlConnection connection, string procedure, string resource)
    {
        var command = connection.CreateCommand();
        command.CommandText = procedure;
        command.CommandType = CommandType.StoredProcedure;
        command.Parameters.AddWithValue("@Resource", resource);
        command.Parameters.AddWithValue("@LockOwner", "Session");
        return command;
    }

    private sealed class Handle(SqlConnection connection, string resource) : IAsyncDisposable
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
