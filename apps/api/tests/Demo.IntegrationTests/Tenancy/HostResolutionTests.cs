using System.Net;
using System.Net.Http.Json;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Microsoft.Data.SqlClient;

namespace Demo.IntegrationTests.Tenancy;

/// <summary>
/// Tenant routes through the API's pipeline, as the tenant API login. The API host caches hosts across tests, so each
/// test's hosts are new names.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class HostResolutionTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly HttpClient _client = sql.Api.CreateClient();
    private readonly string _hostA = $"a-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _hostB = $"b-{Guid.NewGuid():N}.demo.localhost";
    private Guid _tenantA;
    private Guid _tenantB;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "host-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "host-b");
        await TenantRows.AddHostAsync(sql, _tenantA, _hostA);
        await TenantRows.AddHostAsync(sql, _tenantB, _hostB);
    }

    public ValueTask DisposeAsync()
    {
        _client.Dispose();
        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData("/api/storefront/main/probe")]
    [InlineData("/api/backoffice/probe")]
    [InlineData("/api/auth/probe")]
    public async Task Tenant_routes_answer_on_a_tenants_host(string path)
    {
        var response = await SendAsync(path, _hostA);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_tenants_host_scopes_the_request_to_that_tenant_for_ef_core_and_row_level_security()
    {
        await TenantRows.AddStoreAsync(sql, _tenantA, "a-main");
        await TenantRows.AddStoreAsync(sql, _tenantB, "b-main");

        var scopeA = await ScopeAsync(_hostA);
        var scopeB = await ScopeAsync(_hostB);

        scopeA.ShouldBe(new ScopeProbe(_tenantA, ["a-main"], ["a-main"]), new ScopeProbeComparer());
        scopeB.ShouldBe(new ScopeProbe(_tenantB, ["b-main"], ["b-main"]), new ScopeProbeComparer());
    }

    [Fact]
    public async Task A_host_resolves_whatever_its_case_port_or_trailing_dot()
    {
        var host = $"{_hostA.ToUpperInvariant()}.:8443";

        (await ScopeAsync(host)).TenantId.ShouldBe(_tenantA);
    }

    [Fact]
    public async Task A_suspended_tenants_host_gets_404()
    {
        await using (var connection = await sql.OpenAsync())
        await using (var command = new SqlCommand("UPDATE platform.Tenant SET Status = 'Suspended' WHERE Id = @id", connection))
        {
            command.Parameters.AddWithValue("@id", _tenantA);
            (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        }

        var response = await SendAsync("/api/backoffice/test/scope", _hostA);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("/api/backoffice/test/scope")]
    [InlineData("/api/storefront/main/probe")]
    [InlineData("/api/auth/probe")]
    public async Task A_host_no_tenant_owns_gets_404_problem_details_before_the_endpoint_runs(string path)
    {
        var response = await SendAsync(path, $"nobody-{Guid.NewGuid():N}.demo.localhost");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.ReadProblemAsync()).GetProperty("status").GetInt32().ShouldBe(404);
    }

    [Fact]
    public async Task A_user_signed_in_to_another_tenant_gets_404()
    {
        var response = await SendAsync("/api/backoffice/probe", _hostA, signedInTenant: _tenantB.ToString());

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.ReadProblemAsync()).GetProperty("status").GetInt32().ShouldBe(404);
    }

    [Fact]
    public async Task A_signed_in_user_without_a_tenant_gets_404()
    {
        var response = await SendAsync("/api/backoffice/probe", _hostA, signedInTenant: "none");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_user_signed_in_to_the_hosts_tenant_and_an_anonymous_visitor_pass()
    {
        var signedIn = await SendAsync("/api/backoffice/probe", _hostA, signedInTenant: _tenantA.ToString());
        var anonymous = await SendAsync("/api/backoffice/probe", _hostA);

        signedIn.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        anonymous.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private async Task<ScopeProbe> ScopeAsync(string host)
    {
        var response = await SendAsync("/api/backoffice/test/scope", host);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<ScopeProbe>(TestContext.Current.CancellationToken))!;
    }

    private async Task<HttpResponseMessage> SendAsync(string path, string host, string? signedInTenant = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = host;
        if (signedInTenant is not null)
        {
            request.Headers.Add(TestEndpointsStartupFilter.SignedInTenantHeader, signedInTenant);
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private sealed class ScopeProbeComparer : IEqualityComparer<ScopeProbe>
    {
        public bool Equals(ScopeProbe? x, ScopeProbe? y) =>
            x is not null && y is not null && x.TenantId == y.TenantId
            && x.EfStores.SequenceEqual(y.EfStores) && x.SqlStores.SequenceEqual(y.SqlStores);

        public int GetHashCode(ScopeProbe obj) => obj.TenantId.GetHashCode();
    }
}
