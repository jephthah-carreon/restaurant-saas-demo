using Demo.Data.Connections;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Demo.Api.Health;

/// <summary>
/// Whether both logins, the restaurants' and the platform's, can query the main database. Anyone can ask, so one answer
/// is shared for <see cref="_kept"/>, and by everyone who asks while it is being found.
/// </summary>
internal sealed class SqlServerHealthCheck(IDbConnectionFactory connections, TimeProvider time) : IHealthCheck
{
    private static readonly TimeSpan _kept = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(5);

    private readonly Lock _lock = new();
    private Task<HealthCheckResult>? _answer;
    private long _endedAt;

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            if (_answer is null || (_answer.IsCompleted && time.GetElapsedTime(Volatile.Read(ref _endedAt)) >= _kept))
            {
                // SqlClient looks up the host name synchronously and ignores the token, so a server name that no longer
                // resolves would hold the request past the check's timeout; the probe runs on the thread pool and the
                // check stops waiting.
                _answer = Task.Run(AskAsync, CancellationToken.None);
            }

            return _answer.WaitAsync(cancellationToken);
        }
    }

    private async Task<HealthCheckResult> AskAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(_timeout, time);
            await Task.WhenAll(ProbeAsync(DatabaseLogin.App, timeout.Token), ProbeAsync(DatabaseLogin.Platform, timeout.Token));
            return HealthCheckResult.Healthy();
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy(exception: exception);
        }
        finally
        {
            Volatile.Write(ref _endedAt, time.GetTimestamp());
        }
    }

    private async Task ProbeAsync(DatabaseLogin login, CancellationToken cancellationToken)
    {
        await using var connection = connections.Create(DatabaseKeys.Main, login);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        await command.ExecuteScalarAsync(cancellationToken);
    }
}
