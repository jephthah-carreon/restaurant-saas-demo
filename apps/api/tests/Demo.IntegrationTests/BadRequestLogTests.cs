using System.Net;
using Demo.IntegrationTests.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.IntegrationTests;

/// <summary>What a caller sent wrong is answered, not logged as a failure of ours.</summary>
public sealed class BadRequestLogTests(ApiFactory factory)
{
    [Theory]
    [InlineData("/test/problems/bound?count=x", HttpStatusCode.BadRequest, false)]
    [InlineData("/test/problems/bound", HttpStatusCode.BadRequest, false)]
    [InlineData("/test/throw", HttpStatusCode.InternalServerError, true)]
    public async Task Only_a_failure_of_ours_is_logged_as_an_error(string path, HttpStatusCode status, bool logged)
    {
        var lines = new LogLines();
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddLogging(logging => logging.AddProvider(lines))));

        var response = await host.CreateClient().GetAsync(path, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(status);
        lines.Text.Contains("An unhandled exception has occurred", StringComparison.Ordinal).ShouldBe(logged);
    }
}
