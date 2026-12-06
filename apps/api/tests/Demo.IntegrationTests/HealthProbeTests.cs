using System.Net;
using Demo.Api.Health;

namespace Demo.IntegrationTests;

public sealed class HealthProbeTests
{
    [Theory]
    [InlineData(new[] { "--probe" }, true)]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "--probe", "extra" }, false)]
    [InlineData(new[] { "--urls", "http://+:8080" }, false)]
    public void Probe_mode_is_requested_only_by_the_single_probe_argument(string[] args, bool expected) =>
        HealthProbe.IsRequested(args).ShouldBe(expected);

    [Theory]
    [InlineData(HttpStatusCode.OK, 0)]
    [InlineData(HttpStatusCode.ServiceUnavailable, 1)]
    [InlineData(HttpStatusCode.NotFound, 1)]
    public async Task The_exit_code_follows_the_live_endpoint_status(HttpStatusCode status, int expected)
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(status));

        var exitCode = await HealthProbe.RunAsync(HealthProbe.LiveUrl(null), handler);

        exitCode.ShouldBe(expected);
        handler.LastRequest.ShouldBe(new Uri("http://localhost:8080/health/live"));
    }

    [Fact]
    public async Task An_unreachable_api_is_a_failure()
    {
        using var handler = new StubHandler(_ => throw new HttpRequestException("Connection refused."));

        (await HealthProbe.RunAsync(HealthProbe.LiveUrl(null), handler)).ShouldBe(1);
    }

    [Fact]
    public async Task A_slow_api_is_a_failure()
    {
        using var handler = new StubHandler(_ => throw new TaskCanceledException("Timed out."));

        (await HealthProbe.RunAsync(HealthProbe.LiveUrl(null), handler)).ShouldBe(1);
    }

    [Theory]
    [InlineData(null, "http://localhost:8080/health/live")]
    [InlineData("5000", "http://localhost:5000/health/live")]
    [InlineData("8081;8082", "http://localhost:8081/health/live")]
    public void The_port_comes_from_the_http_ports_setting(string? httpPorts, string expected) =>
        HealthProbe.LiveUrl(httpPorts).ShouldBe(new Uri(expected));

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public Uri? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request.RequestUri;
            return Task.FromResult(respond(request));
        }
    }
}
