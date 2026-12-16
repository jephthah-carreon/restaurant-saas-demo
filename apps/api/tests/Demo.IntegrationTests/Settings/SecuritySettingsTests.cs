using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Errors;

namespace Demo.IntegrationTests.Settings;

/// <summary>
/// The restaurant's security settings: any member reads them, only the Owner changes them, and a shared demo
/// restaurant shows them read-only.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class SecuritySettingsTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Path = "/api/backoffice/settings/security";

    private readonly string _hostA = $"a-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _hostB = $"b-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private Guid _tenantA;
    private Guid _tenantB;
    private string _owner = string.Empty;
    private string _member = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "settings-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "settings-b");
        await TenantRows.AddHostAsync(sql, _tenantA, _hostA);
        await TenantRows.AddHostAsync(sql, _tenantB, _hostB);
        _owner = SignInRows.NewEmail("owner");
        var ownerId = await SignInRows.AddAccountAsync(sql, _owner, _password);
        await SignInRows.AddOwnerAsync(sql, _tenantA, ownerId);
        await SignInRows.AddOwnerAsync(sql, _tenantB, ownerId);
        _member = SignInRows.NewEmail("member");
        var memberId = await SignInRows.AddAccountAsync(sql, _member, _password);
        await SignInRows.AddMemberAsync(sql, _tenantA, memberId);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Without_a_settings_row_mfa_is_not_required_and_the_owner_can_change_it()
    {
        using var owner = await SignedInAsync(_hostA, _owner);

        var settings = await GetAsync(owner);

        settings.GetProperty("requireStaffMfa").GetBoolean().ShouldBeFalse();
        settings.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        settings.GetProperty("readOnlyReason").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task The_owner_turns_the_setting_on_and_off()
    {
        using var owner = await SignedInAsync(_hostA, _owner);

        using var on = await owner.PutAsJsonAsync(Path, new { requireStaffMfa = true }, TestContext.Current.CancellationToken);
        var afterOn = await GetAsync(owner);
        using var off = await owner.PutAsJsonAsync(Path, new { requireStaffMfa = false }, TestContext.Current.CancellationToken);
        var afterOff = await GetAsync(owner);

        on.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(on)).GetProperty("requireStaffMfa").GetBoolean().ShouldBeTrue();
        afterOn.GetProperty("requireStaffMfa").GetBoolean().ShouldBeTrue();
        off.StatusCode.ShouldBe(HttpStatusCode.OK);
        afterOff.GetProperty("requireStaffMfa").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_member_who_is_not_the_owner_reads_the_setting_but_cannot_change_it()
    {
        using var member = await SignedInAsync(_hostA, _member);

        var settings = await GetAsync(member);
        using var response = await member.PutAsJsonAsync(Path, new { requireStaffMfa = true }, TestContext.Current.CancellationToken);

        settings.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        settings.GetProperty("readOnlyReason").GetString().ShouldBe("Your role can't change security settings.");
        await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, "permission.denied");
        (await GetAsync(member)).GetProperty("requireStaffMfa").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_shared_demo_restaurant_shows_the_setting_read_only()
    {
        await TenantRows.MarkSeededAsync(sql, _tenantA);
        using var owner = await SignedInAsync(_hostA, _owner);

        var settings = await GetAsync(owner);
        using var response = await owner.PutAsJsonAsync(Path, new { requireStaffMfa = true }, TestContext.Current.CancellationToken);

        settings.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        settings.GetProperty("readOnlyReason").GetString()
            .ShouldBe("This is a shared demo restaurant, so its security settings can't be changed.");
        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "settings.shared_tenant");
        (await GetAsync(owner)).GetProperty("requireStaffMfa").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task The_setting_belongs_to_one_restaurant()
    {
        using var ownerA = await SignedInAsync(_hostA, _owner);
        using var ownerB = await SignedInAsync(_hostB, _owner);

        (await ownerA.PutAsJsonAsync(Path, new { requireStaffMfa = true }, TestContext.Current.CancellationToken)).StatusCode
            .ShouldBe(HttpStatusCode.OK);

        (await GetAsync(ownerB)).GetProperty("requireStaffMfa").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_change_without_the_value_is_a_validation_problem()
    {
        using var owner = await SignedInAsync(_hostA, _owner);

        using var response = await owner.PutAsJsonAsync(Path, new { }, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    public async Task The_settings_need_a_session(string method)
    {
        using var browser = SignInRows.Browser(sql.Api, _hostA);
        using var request = new HttpRequestMessage(new HttpMethod(method), Path)
        {
            Content = method == "PUT" ? JsonContent.Create(new { requireStaffMfa = true }) : null,
        };

        using var response = await browser.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_cross_site_change_is_refused()
    {
        using var owner = await SignedInAsync(_hostA, _owner);
        using var request = new HttpRequestMessage(HttpMethod.Put, Path) { Content = JsonContent.Create(new { requireStaffMfa = true }) };
        request.Options.Set(BrowserAppHandler.AsIs, true);
        request.Headers.Add("Sec-Fetch-Site", "cross-site");

        using var response = await owner.SendAsync(request, TestContext.Current.CancellationToken);

        await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.CsrfOriginRefused.Code);
        (await GetAsync(owner)).GetProperty("requireStaffMfa").GetBoolean().ShouldBeFalse();
    }

    private async Task<HttpClient> SignedInAsync(string host, string email)
    {
        var browser = SignInRows.Browser(sql.Api, host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return browser;
    }

    private static async Task<JsonElement> GetAsync(HttpClient browser)
    {
        using var response = await browser.GetAsync(Path, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await ReadAsync(response);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

    private static async Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        (await ReadAsync(response)).GetProperty("code").GetString().ShouldBe(code);
    }
}
