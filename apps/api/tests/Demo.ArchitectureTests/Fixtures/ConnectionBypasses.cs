using Microsoft.Data.SqlClient;

namespace Demo.ArchitectureTests.Fixtures;

/// <summary>Code that skips the connection factory, for the connection rules to find.</summary>
internal static class ConnectionBypasses
{
    public static SqlBulkCopy BulkCopyFromConnectionString(string connectionString) => new(connectionString);

    public static async Task<int> AdapterFromConnectionStringAsync(string connectionString)
    {
        await Task.Yield();
        using var adapter = new SqlDataAdapter("SELECT 1", connectionString);
        return adapter.UpdateBatchSize;
    }

    public static Func<SqlConnection, Task> OpenInALambda() => connection => connection.OpenAsync();
}
