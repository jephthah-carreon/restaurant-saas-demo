using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Hosting;
using Demo.Platform.Errors;

namespace Demo.IntegrationTests;

/// <summary>D5.8: every problem the API writes carries a catalogued code, and the catalogue is exported to the frontend.</summary>
public sealed class ErrorCodeTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Theory]
    [InlineData("/test/problems/unauthorized", HttpStatusCode.Unauthorized, "request.unauthenticated")]
    [InlineData("/test/problems/bound?count=many", HttpStatusCode.BadRequest, "request.rejected")]
    [InlineData("/test/problems/nowhere", HttpStatusCode.NotFound, "request.not_found")]
    [InlineData("/test/problems/crash", HttpStatusCode.InternalServerError, "server.error")]
    public async Task A_problem_the_framework_writes_gets_the_general_code_for_its_status(string path, HttpStatusCode status, string code)
    {
        var problem = await ProblemAsync(path, status);

        problem.GetProperty("code").GetString().ShouldBe(code);
        problem.GetProperty("title").GetString().ShouldBe(ErrorCatalogue.Find(code)!.Title);
        problem.TryGetProperty("errors", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task A_problem_with_a_code_outside_the_catalogue_never_reaches_the_client()
    {
        var problem = await ProblemAsync("/test/problems/uncatalogued", HttpStatusCode.InternalServerError);

        problem.GetProperty("code").GetString().ShouldBe(ErrorCatalogue.ServerError.Code);
        problem.GetRawText().ShouldNotContain("made.up");
    }

    [Theory]
    [InlineData("storefront")]
    [InlineData("backoffice")]
    [InlineData("platform")]
    public async Task Each_document_exports_every_catalogued_code(string name)
    {
        var document = await _client.GetFromJsonAsync<JsonElement>($"/api/openapi/{name}.json", TestContext.Current.CancellationToken);

        var schema = document.GetProperty("components").GetProperty("schemas").GetProperty("ErrorCode");
        schema.GetProperty("enum").EnumerateArray().Select(code => code.GetString())
            .ShouldBe(ErrorCatalogue.All.Select(error => error.Code));
        schema.GetProperty("description").GetString().ShouldNotBeNull().ShouldContain("permission.denied");
    }

    private async Task<JsonElement> ProblemAsync(string path, HttpStatusCode status)
    {
        using var response = await _client.GetAsync(path, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/problem+json");
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }
}
