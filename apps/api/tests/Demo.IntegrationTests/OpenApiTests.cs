using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Hosting;

namespace Demo.IntegrationTests;

public sealed class OpenApiTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Theory]
    [InlineData("storefront", "Demo Storefront API")]
    [InlineData("backoffice", "Demo Back Office API")]
    [InlineData("platform", "Demo Platform API")]
    public async Task Each_document_is_served_and_includes_its_own_and_auth_endpoints(string name, string title)
    {
        var document = await GetDocumentAsync(name);

        document.GetProperty("info").GetProperty("title").GetString().ShouldBe(title);
        var paths = document.GetProperty("paths").EnumerateObject().Select(path => path.Name).ToList();
        paths.ShouldContain("/test/docs/auth");
        if (name == "storefront")
        {
            paths.ShouldContain("/test/docs/storefront");
        }
        else
        {
            paths.ShouldNotContain("/test/docs/storefront");
        }

        paths.ShouldNotContain("/test/json/echo");
    }

    [Theory]
    [InlineData("storefront")]
    [InlineData("backoffice")]
    [InlineData("platform")]
    public async Task Each_document_has_no_carriage_returns_so_it_is_the_same_on_every_os(string name)
    {
        var response = await _client.GetAsync($"/api/openapi/{name}.json", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        body.ShouldNotContain("\\r");
    }

    [Fact]
    public async Task An_unknown_document_is_not_found()
    {
        var response = await _client.GetAsync("/api/openapi/unknown.json", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private async Task<JsonElement> GetDocumentAsync(string name)
    {
        var response = await _client.GetAsync($"/api/openapi/{name}.json", TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }
}
