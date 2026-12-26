using System.Net;
using System.Text;
using Demo.IntegrationTests.Hosting;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests;

/// <summary>Bodies are limited to 64 KB unless an endpoint says otherwise (D21.2 (3)), over a real socket.</summary>
public sealed class RequestBodyLimitTests : IAsyncLifetime
{
    private const int DefaultLimit = 64 * 1024;

    private readonly ApiFactory _factory = new();
    private HttpClient _client = null!;

    public ValueTask InitializeAsync()
    {
        _factory.UseKestrel(0);
        _client = _factory.CreateClient();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task A_body_over_the_limit_is_refused()
    {
        var response = await PostAsync(DefaultLimit + 1);

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        (await response.ReadProblemAsync()).GetProperty("code").GetString().ShouldBe("request.rejected");
    }

    [Fact]
    public async Task A_body_at_the_limit_is_read() =>
        (await PostAsync(DefaultLimit)).StatusCode.ShouldBe(HttpStatusCode.OK);

    [Fact]
    public void Only_the_photo_upload_and_the_webhook_may_take_more()
    {
        var raised = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>() is { } limit
                && limit.MaxRequestBodySize is not <= DefaultLimit)
            .Select(endpoint => endpoint.RoutePattern.RawText)
            .Distinct()
            .Order(StringComparer.Ordinal);

        raised.ShouldBe(["/api/backoffice/menu/images", "/api/webhooks/{provider}/{market}"]);
    }

    private Task<HttpResponseMessage> PostAsync(int size)
    {
        const string Start = """{"count":3,"status":"onHold","at":"2026-12-05T02:30:00Z","note":" """;
        var body = Start + new string('x', size - Start.Length - 2) + "\"}";
        return _client.PostAsync(
            "/test/json/echo", new StringContent(body, Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);
    }
}
