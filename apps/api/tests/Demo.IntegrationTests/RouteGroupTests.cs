using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Hosting;

namespace Demo.IntegrationTests;

/// <summary>Route groups and the kind of host each answers on. Tenant hosts need the database: see HostResolutionTests.</summary>
public sealed class RouteGroupTests(ApiFactory factory)
{
    private const string Landing = "demo.localhost";
    private const string Platform = "admin.demo.localhost";
    private const string Tenant = "acme.demo.localhost";

    private readonly HttpClient _client = factory.CreateClient();

    [Theory]
    [InlineData("/api/platform/probe", Platform)]
    [InlineData("/api/webhooks/probe", Landing)]
    [InlineData("/api/webhooks/probe", "DEMO.localhost.:8443")]
    public async Task Platform_and_webhook_groups_serve_endpoints_under_their_prefix_on_their_host(string path, string host)
    {
        var response = await SendAsync(path, host);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData("/api/storefront/acme/probe", Landing)]
    [InlineData("/api/storefront/acme/probe", Platform)]
    [InlineData("/api/storefront/test/host", Landing)]
    [InlineData("/api/storefront/test/host", Platform)]
    [InlineData("/hubs/test/host", Landing)]
    [InlineData("/hubs/test/host", Platform)]
    [InlineData("/api/backoffice/probe", Landing)]
    [InlineData("/api/backoffice/probe", Platform)]
    [InlineData("/api/auth/probe", Landing)]
    [InlineData("/api/auth/probe", Platform)]
    [InlineData("/api/platform/probe", Landing)]
    [InlineData("/api/platform/probe", Tenant)]
    [InlineData("/api/webhooks/probe", Platform)]
    [InlineData("/api/webhooks/probe", Tenant)]
    public async Task Each_group_answers_404_problem_details_on_another_kind_of_host(string path, string host)
    {
        var response = await SendAsync(path, host);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.ReadProblemAsync()).GetProperty("status").GetInt32().ShouldBe(404);
    }

    [Theory]
    [InlineData("/health/live", Tenant)]
    [InlineData("/health/live", "anything.example")]
    [InlineData("/api/openapi/storefront.json", Tenant)]
    [InlineData("/api/openapi/platform.json", Landing)]
    public async Task Health_and_documents_answer_on_any_host(string path, string host)
    {
        var response = await SendAsync(path, host);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("storefront", "/api/storefront/{storeSlug}/probe")]
    [InlineData("backoffice", "/api/backoffice/probe")]
    [InlineData("platform", "/api/platform/probe")]
    public async Task Each_document_lists_its_own_group_and_auth_but_not_webhooks(string document, string ownProbe)
    {
        var response = await _client.GetAsync($"/api/openapi/{document}.json", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

        var probes = body.GetProperty("paths").EnumerateObject()
            .Select(path => path.Name)
            .Where(path => path.EndsWith("/probe", StringComparison.Ordinal));

        probes.ShouldBe([ownProbe, "/api/auth/probe"], ignoreOrder: true);
    }

    private async Task<HttpResponseMessage> SendAsync(string path, string host)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = host;
        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
