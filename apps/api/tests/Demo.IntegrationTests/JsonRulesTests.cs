using System.Net;
using System.Text;
using Demo.IntegrationTests.Hosting;

namespace Demo.IntegrationTests;

public sealed class JsonRulesTests(ApiFactory factory)
{
    private const string ValidBody = """{"count":3,"status":"onHold","at":"2026-12-05T10:30:00+08:00","note":"hi"}""";

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task A_valid_body_round_trips_with_the_instant_in_utc()
    {
        var response = await PostAsync(ValidBody);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .ShouldBe("""{"count":3,"status":"onHold","at":"2026-12-05T02:30:00Z","note":"hi"}""");
    }

    [Fact]
    public async Task Responses_write_nulls_enums_as_camel_case_strings_and_instants_with_z()
    {
        var json = await _client.GetStringAsync("/test/json/sample", TestContext.Current.CancellationToken);

        json.ShouldBe("""{"count":3,"status":"onHold","at":"2026-12-05T02:30:00Z","note":null}""");
    }

    [Theory]
    [InlineData("instant without an offset", """{"count":3,"status":"onHold","at":"2026-12-05T10:30:00","note":null}""")]
    [InlineData("number sent as a string", """{"count":"3","status":"onHold","at":"2026-12-05T02:30:00Z","note":null}""")]
    [InlineData("property in the wrong case", """{"Count":3,"status":"onHold","at":"2026-12-05T02:30:00Z","note":null}""")]
    [InlineData("unknown property", """{"count":3,"status":"onHold","at":"2026-12-05T02:30:00Z","note":null,"extra":1}""")]
    [InlineData("duplicate property", """{"count":3,"count":4,"status":"onHold","at":"2026-12-05T02:30:00Z","note":null}""")]
    [InlineData("enum sent as a number", """{"count":3,"status":1,"at":"2026-12-05T02:30:00Z","note":null}""")]
    [InlineData("list of enum names", """{"count":3,"status":"active,onHold","at":"2026-12-05T02:30:00Z","note":null}""")]
    [InlineData("syntax error", """{"count":3,""")]
    public async Task A_body_breaking_a_rule_is_rejected_as_malformed_json(string rule, string body)
    {
        var response = await PostAsync(body);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, rule);
        var problem = await response.ReadProblemAsync();
        problem.GetProperty("code").GetString().ShouldBe("request.malformed_json", rule);
        problem.GetProperty("status").GetInt32().ShouldBe(400, rule);
    }

    private Task<HttpResponseMessage> PostAsync(string body) =>
        _client.PostAsync(
            "/test/json/echo",
            new StringContent(body, Encoding.UTF8, "application/json"),
            TestContext.Current.CancellationToken);
}
