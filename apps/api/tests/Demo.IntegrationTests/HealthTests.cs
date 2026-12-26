using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Demo.Api.Health;
using Demo.Data.Connections;
using Demo.IntegrationTests.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests;

public sealed class HealthTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Live_is_healthy_without_checking_dependencies()
    {
        var response = await _client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe("Healthy");
    }

    [Fact]
    public async Task Ready_is_503_with_a_status_only_body_when_sql_server_is_unreachable()
    {
        var response = await _client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe("Unhealthy");
    }

    [Fact]
    public async Task Ready_answers_within_its_timeout_when_sql_server_accepts_but_never_replies()
    {
        using var silentServer = new TcpListener(IPAddress.Loopback, 0);
        silentServer.Start();
        var port = ((IPEndPoint)silentServer.LocalEndpoint).Port;
        await using var silentFactory = factory.WithWebHostBuilder(builder => builder.UseSetting(
            "ConnectionStrings:Demo", $"Server=tcp:127.0.0.1,{port};User Id=sa;Password=unused;Encrypt=False"));
        using var client = silentFactory.CreateClient();
        var elapsed = Stopwatch.StartNew();

        var response = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        elapsed.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(8));
    }

    [Fact]
    public async Task Ready_asks_sql_server_once_for_all_who_ask_at_the_same_time()
    {
        var connections = new CountedConnections();
        await using var counted = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IDbConnectionFactory>(connections)));
        using var client = counted.CreateClient();

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => client.GetAsync("/health/ready", TestContext.Current.CancellationToken)));

        connections.Logins.Order().ShouldBe([DatabaseLogin.App, DatabaseLogin.Platform]);
    }

    [Fact]
    public async Task Ready_asks_sql_server_again_once_its_answer_is_old()
    {
        var connections = new CountedConnections();
        var time = new FakeTimeProvider();
        var check = new SqlServerHealthCheck(connections, time);
        var context = new HealthCheckContext();

        await check.CheckHealthAsync(context, TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromSeconds(1));
        await check.CheckHealthAsync(context, TestContext.Current.CancellationToken);
        connections.Logins.Count.ShouldBe(2);

        time.Advance(TimeSpan.FromSeconds(1));
        await check.CheckHealthAsync(context, TestContext.Current.CancellationToken);
        connections.Logins.Count.ShouldBe(4);
    }

    /// <summary>Counts the connections asked for, none of which open.</summary>
    private sealed class CountedConnections : IDbConnectionFactory
    {
        public ConcurrentQueue<DatabaseLogin> Logins { get; } = new();

        public DbConnection Create(string databaseKey, DatabaseLogin login = DatabaseLogin.App) => throw new NotSupportedException();

        public string ConnectionString(string databaseKey, DatabaseLogin login = DatabaseLogin.App) => throw new NotSupportedException();

        public DbConnection CreateMaster(string databaseKey) => throw new NotSupportedException();

        public Task<DbConnection> OpenAsync(string databaseKey, CancellationToken cancellationToken, DatabaseLogin login = DatabaseLogin.App)
        {
            Logins.Enqueue(login);
            throw new InvalidOperationException("No database.");
        }
    }
}
