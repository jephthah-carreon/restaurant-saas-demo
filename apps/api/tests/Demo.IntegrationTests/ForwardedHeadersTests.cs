using System.Net.Http.Json;
using Demo.IntegrationTests.Hosting;

namespace Demo.IntegrationTests;

public sealed class ForwardedHeadersTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Forwarded_headers_from_the_proxy_network_are_applied()
    {
        var seen = await SendFromAsync("10.89.0.5");

        seen.ShouldBe(new RequestProbe("https", "203.0.113.7"));
    }

    [Fact]
    public async Task Forwarded_headers_from_any_other_address_are_ignored()
    {
        var seen = await SendFromAsync("192.0.2.9");

        seen.ShouldBe(new RequestProbe("http", "192.0.2.9"));
    }

    [Fact]
    public async Task Forwarded_headers_are_ignored_when_no_proxy_network_is_configured()
    {
        using var unconfigured = factory.WithWebHostBuilder(builder => builder.UseSetting("App:TrustedProxyNetwork", string.Empty));

        var seen = await SendFromAsync("10.89.0.5", unconfigured.CreateClient());

        seen.ShouldBe(new RequestProbe("http", "10.89.0.5"));
    }

    private Task<RequestProbe?> SendFromAsync(string remoteIp) => SendFromAsync(remoteIp, _client);

    private static async Task<RequestProbe?> SendFromAsync(string remoteIp, HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/test/request");
        request.Headers.Add(TestEndpointsStartupFilter.RemoteIpHeader, remoteIp);
        request.Headers.Add("X-Forwarded-For", "203.0.113.7");
        request.Headers.Add("X-Forwarded-Proto", "https");

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return await response.Content.ReadFromJsonAsync<RequestProbe>(TestContext.Current.CancellationToken);
    }
}
