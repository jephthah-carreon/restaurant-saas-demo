using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Demo.IntegrationTests.Hosting;

internal static class ProblemResponse
{
    public static async Task<JsonElement> ReadProblemAsync(this HttpResponseMessage response)
    {
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/problem+json");
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    /// <summary>Checks the response is a problem with this status and code.</summary>
    public static async Task ShouldBeAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        (await response.ReadProblemAsync()).GetProperty("code").GetString().ShouldBe(code);
    }
}
