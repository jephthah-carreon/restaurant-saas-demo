using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Demo.IntegrationTests.Hosting;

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
}
