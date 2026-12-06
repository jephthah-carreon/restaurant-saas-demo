using Demo.Data.Connections;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Demo.Api.Health;

internal sealed class SqlServerHealthCheck(IDbConnectionFactory connections) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        // SqlClient looks up the host name synchronously and ignores the token, so a server name that no longer resolves
        // would hold the request past the check's timeout; the probe runs on the thread pool and the check stops waiting.
        return Task.Run(() => ProbeAsync(cancellationToken), cancellationToken).WaitAsync(cancellationToken);
    }

    private async Task<HealthCheckResult> ProbeAsync(CancellationToken cancellationToken)
    {
        await using var connection = connections.Create(DatabaseKeys.Main);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        await command.ExecuteScalarAsync(cancellationToken);

        return HealthCheckResult.Healthy();
    }
}
