using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Demo.Api.Health;

internal sealed class SqlServerHealthCheck(IConfiguration configuration) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var connectionString = configuration.GetConnectionString(HealthExtensions.ConnectionStringName)
            ?? throw new InvalidOperationException($"ConnectionStrings:{HealthExtensions.ConnectionStringName} is not set.");

        // SqlClient looks up the host name synchronously and ignores the token, so a server name that no longer resolves
        // would hold the request past the check's timeout; the probe runs on the thread pool and the check stops waiting.
        return Task.Run(() => ProbeAsync(connectionString, cancellationToken), cancellationToken).WaitAsync(cancellationToken);
    }

    private static async Task<HealthCheckResult> ProbeAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        await command.ExecuteScalarAsync(cancellationToken);

        return HealthCheckResult.Healthy();
    }
}
