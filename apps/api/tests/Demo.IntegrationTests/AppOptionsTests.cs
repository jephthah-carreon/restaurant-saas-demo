using Demo.IntegrationTests.Hosting;
using Microsoft.Extensions.Options;

namespace Demo.IntegrationTests;

/// <summary>The API doesn't start with settings that would quietly turn something off.</summary>
public sealed class AppOptionsTests(ApiFactory factory)
{
    [Theory]
    [InlineData("App:BaseDomain", "", "BaseDomain")]
    [InlineData("App:TrustedProxyNetwork", "172.29.10.0/33", "App:TrustedProxyNetwork must be a CIDR range")]
    public async Task A_bad_setting_stops_the_start(string key, string value, string message)
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.UseSetting(key, value));

        Should.Throw<OptionsValidationException>(host.CreateClient).Message.ShouldContain(message);
    }
}
