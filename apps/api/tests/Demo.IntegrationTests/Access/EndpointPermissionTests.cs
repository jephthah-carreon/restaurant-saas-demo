using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;

namespace Demo.IntegrationTests.Access;

/// <summary>D8.3 (1), (2): endpoints refuse a member whose role lacks the declared permission, naming it.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class EndpointPermissionTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string NeedsReports = "/api/backoffice/test/needs-reports";
    private const string Undeclared = "/api/backoffice/test/undeclared";
    private const string Settings = "/api/backoffice/settings/security";

    private readonly string _host = $"perm-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private Guid _tenant;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "perm");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(SystemRoleKeys.Owner)]
    [InlineData(SystemRoleKeys.Manager)]
    [InlineData(SystemRoleKeys.Reports)]
    public async Task A_system_role_with_the_permission_gets_through(string systemKey)
    {
        using var browser = await MemberAsync(systemKey);

        using var response = await browser.GetAsync(NeedsReports, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_custom_role_gets_through_with_the_stored_permission()
    {
        using var browser = await MemberAsync(null, Permissions.Reports.Read);

        using var response = await browser.GetAsync(NeedsReports, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_role_without_the_permission_gets_403_permission_denied_naming_it()
    {
        using var browser = await MemberAsync(null, Permissions.Menus.Read);

        using var response = await browser.GetAsync(NeedsReports, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        problem.GetProperty("code").GetString().ShouldBe("permission.denied");
        problem.GetProperty("permission").GetString().ShouldBe(Permissions.Reports.Read);
    }

    [Fact]
    public async Task A_stored_key_the_catalogue_does_not_have_grants_nothing()
    {
        using var browser = await MemberAsync(null, "reports.read.retired");

        using var response = await browser.GetAsync(NeedsReports, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_permission_endpoint_needs_a_session()
    {
        using var browser = SignInRows.Browser(sql.Api, _host);

        using var response = await browser.GetAsync(NeedsReports, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_endpoint_that_declares_nothing_is_refused_even_to_the_owner()
    {
        using var browser = await MemberAsync(SystemRoleKeys.Owner);

        using var response = await browser.GetAsync(Undeclared, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        problem.GetProperty("code").GetString().ShouldBe("permission.denied");
    }

    [Fact]
    public async Task Security_settings_change_with_settings_write_not_with_the_owner_role()
    {
        using var writer = await MemberAsync(null, Permissions.Settings.Read, Permissions.Settings.Write);
        using var manager = await MemberAsync(SystemRoleKeys.Manager);

        using var allowed = await writer.PutAsJsonAsync(Settings, new { requireStaffMfa = true }, TestContext.Current.CancellationToken);
        using var refused = await manager.PutAsJsonAsync(Settings, new { requireStaffMfa = false }, TestContext.Current.CancellationToken);

        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await refused.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("permission").GetString().ShouldBe(Permissions.Settings.Write);
    }

    [Fact]
    public async Task A_member_with_no_permissions_still_reads_the_security_settings()
    {
        using var browser = await MemberAsync(null);

        using var response = await browser.GetAsync(Settings, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("canChange").GetBoolean().ShouldBeFalse();
    }

    private async Task<HttpClient> MemberAsync(string? systemKey, params string[] permissionKeys)
    {
        var email = SignInRows.NewEmail("member");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        await SignInRows.AddMemberWithRoleAsync(sql, _tenant, userId, systemKey, permissionKeys);
        var browser = SignInRows.Browser(sql.Api, _host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return browser;
    }
}
