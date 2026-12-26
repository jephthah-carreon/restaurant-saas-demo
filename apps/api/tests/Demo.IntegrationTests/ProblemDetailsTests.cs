using System.Net;
using System.Text;
using Demo.IntegrationTests.Hosting;

namespace Demo.IntegrationTests;

public sealed class ProblemDetailsTests(ApiFactory factory)
{
    private const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task An_unhandled_exception_returns_500_problem_details_with_the_incoming_trace_id()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/test/throw");
        request.Headers.Add("traceparent", $"00-{TraceId}-00f067aa0ba902b7-01");

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        var problem = await response.ReadProblemAsync();
        problem.GetProperty("traceId").GetString().ShouldBe(TraceId);
        problem.TryGetProperty("detail", out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("/test/json/sample")]
    [InlineData("/test/throw")]
    [InlineData("/api/does-not-exist")]
    public async Task Every_response_names_its_trace(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("traceparent", $"00-{TraceId}-00f067aa0ba902b7-01");

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        response.Headers.GetValues("traceparent").ShouldHaveSingleItem().ShouldMatch($"^00-{TraceId}-[0-9a-f]{{16}}-0[01]$");
    }

    [Fact]
    public async Task An_unknown_route_returns_404_problem_details_with_a_trace_id()
    {
        var response = await _client.GetAsync("/api/does-not-exist", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var problem = await response.ReadProblemAsync();
        problem.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task A_body_with_the_wrong_content_type_keeps_its_status_code_with_the_general_code()
    {
        var response = await _client.PostAsync(
            "/test/json/echo",
            new StringContent("count=3", Encoding.UTF8, "text/plain"),
            TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
        (await response.ReadProblemAsync()).GetProperty("code").GetString().ShouldBe("request.rejected");
    }
}
