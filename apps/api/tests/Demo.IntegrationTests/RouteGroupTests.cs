using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Hosting;

namespace Demo.IntegrationTests;

public sealed class RouteGroupTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Theory]
    [InlineData("/api/storefront/acme/probe")]
    [InlineData("/api/backoffice/probe")]
    [InlineData("/api/auth/probe")]
    [InlineData("/api/platform/probe")]
    [InlineData("/api/webhooks/probe")]
    public async Task Each_group_serves_endpoints_under_its_prefix(string path)
    {
        var response = await _client.GetAsync(path, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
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
}
