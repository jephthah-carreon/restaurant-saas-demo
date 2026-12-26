using Demo.IntegrationTests.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.IntegrationTests;

public sealed class LogLevelTests(ApiFactory factory)
{
    [Fact]
    public void The_text_of_queries_stays_out_of_the_log()
    {
        var log = factory.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Microsoft.EntityFrameworkCore.Database.Command");

        log.IsEnabled(LogLevel.Information).ShouldBeFalse();
        log.IsEnabled(LogLevel.Warning).ShouldBeTrue();
    }
}
