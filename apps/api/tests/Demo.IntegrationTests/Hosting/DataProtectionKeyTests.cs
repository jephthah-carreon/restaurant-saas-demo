using Demo.IntegrationTests.Sql;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Hosting;

/// <summary>
/// The keys that encrypt session, second-step and antiforgery cookies live in <c>DataProtection:KeysPath</c> when it is
/// set, so a new API container still reads the cookies the last one issued.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class DataProtectionKeyTests(SqlServerFixture sql) : IDisposable
{
    private readonly DirectoryInfo _keys = Directory.CreateTempSubdirectory("demo-keys-");

    public void Dispose() => _keys.Delete(recursive: true);

    [Fact]
    public async Task A_new_api_instance_reads_what_the_last_one_protected()
    {
        string protectedText;
        await using (var first = WithKeys())
        {
            protectedText = Protector(first).Protect("session");
        }

        await using var second = WithKeys();

        _keys.GetFiles("key-*.xml").ShouldNotBeEmpty();
        Protector(second).Unprotect(protectedText).ShouldBe("session");
    }

    private WebApplicationFactory<Program> WithKeys() =>
        sql.Api.WithWebHostBuilder(builder => builder.UseSetting("DataProtection:KeysPath", _keys.FullName));

    private static IDataProtector Protector(WebApplicationFactory<Program> api) =>
        api.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test");
}
