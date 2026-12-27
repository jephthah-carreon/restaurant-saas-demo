using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Demo.Api.Access;
using Demo.Api.Support;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Access;

/// <summary>
/// Permission matrix (D8.3 (6)): every tenant-host endpoint against each seeded role, a single-store Manager, a
/// signed-out caller and a support session (D1.2k), with the expected answer worked out from the endpoint's declaration and the role's set in code. An
/// endpoint any staff member may call is called once, as the first role, in a session of its own. Writes the matrix as Markdown
/// to <c>PERMISSION_MATRIX_PATH</c> (CI publishes it).
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PermissionMatrixTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string SupportSessionColumn = "Support session";
    private const string SignedOutColumn = "Signed out";
    private static readonly string[] _tenantHostPrefixes = ["/api/backoffice", "/api/storefront", "/api/auth"];

    private readonly string _host = $"matrix-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private readonly List<Actor> _actors = [];
    private Guid _tenant;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        var tenant = _tenant = await TenantRows.AddPlacedTenantAsync(sql, "matrix");
        await TenantRows.AddHostAsync(sql, tenant, _host);
        await TenantRows.AddStoreAsync(sql, tenant, "main");
        await TenantRows.AddStoreAsync(sql, tenant, "second");
        await TenantRows.ProvisionMenuAsync(sql, tenant);

        foreach (var role in SystemRoles.All)
        {
            _actors.Add(await AddActorAsync(tenant, role.Name, role, role.Key, allStores: true));
        }

        foreach (var role in CustomRoleTemplates.All)
        {
            _actors.Add(await AddActorAsync(tenant, role.Name, role, systemKey: null, allStores: true));
        }

        _actors.Add(await AddActorAsync(tenant, "Manager (1 store)", SystemRoles.Manager, SystemRoleKeys.Manager, allStores: false));
        // Holds every Owner permission but works in one store, so the all-stores check shows in the matrix.
        _actors.Add(await AddActorAsync(
            tenant, "Owner's permissions (1 store)", SystemRoles.Owner with { Key = "one-store-owner" }, systemKey: null, allStores: false));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Every_role_gets_what_each_endpoint_declares_and_the_matrix_is_written()
    {
        var endpoints = TenantHostEndpoints();
        endpoints.ShouldContain(endpoint => endpoint.Access.Any(access => access.Kind == EndpointAccessKind.Permission));
        var cells = new Dictionary<(string Endpoint, string Actor), string>();
        var mismatches = new List<string>();
        var expectedCells = new List<string>();

        using (var signedOut = SignInRows.Browser(sql.Api, _host))
        {
            foreach (var endpoint in endpoints.Where(endpoint => endpoint.Access.Count > 0))
            {
                if (endpoint.Access.All(access => access.Kind == EndpointAccessKind.Anonymous))
                {
                    cells[(endpoint.Key, SignedOutColumn)] = "anyone";
                    continue;
                }

                var (actual, _) = await CallAsync(signedOut, endpoint);
                cells[(endpoint.Key, SignedOutColumn)] = actual == "401" ? "⛔ 401" : $"❓ {actual}";
                if (actual != "401")
                {
                    mismatches.Add($"signed out {endpoint.Key}: expected 401, got {actual}");
                }
            }
        }

        foreach (var endpoint in endpoints.Where(endpoint => endpoint.Access.Count > 0
            && endpoint.Access.All(access => access.Kind != EndpointAccessKind.Permission)
            && endpoint.Access.Any(access => access.Kind == EndpointAccessKind.SignedIn)))
        {
            using var browser = SignInRows.Browser(sql.Api, _host);
            await SignInRows.SignedInAsync(browser, _actors[0].Email, _password);
            var (actual, status) = await CallAsync(browser, endpoint);
            cells[(endpoint.Key, _actors[0].Name)] = actual == "allowed" ? $"✅ {status}" : $"❓ {actual}";
            if (actual != "allowed")
            {
                mismatches.Add($"{_actors[0].Name} {endpoint.Key}: expected allowed, got {actual}");
            }
        }

        foreach (var actor in _actors)
        {
            using var browser = SignInRows.Browser(sql.Api, _host);
            await SignInRows.SignedInAsync(browser, actor.Email, _password);
            foreach (var endpoint in endpoints)
            {
                var permissions = endpoint.Access.Where(access => access.Kind == EndpointAccessKind.Permission).Select(access => access.Permission!).ToList();
                if (endpoint.Access.Count == 0)
                {
                    cells[(endpoint.Key, actor.Name)] = "undeclared";
                    mismatches.Add($"{endpoint.Key} declares no access rule");
                    continue;
                }

                if (permissions.Count == 0)
                {
                    cells.TryAdd((endpoint.Key, actor.Name), endpoint.Access.Any(access => access.Kind == EndpointAccessKind.SignedIn) ? "any staff" : "anyone");
                    continue;
                }

                var expected = permissions.FirstOrDefault(permission => !actor.Permissions.Contains(permission)) is { } missing
                    ? $"403 {missing}"
                    : endpoint.AllStores && !actor.AllStores ? "403 all stores" : "allowed";
                expectedCells.Add(expected);
                var (actual, status) = await CallAsync(browser, endpoint);
                cells[(endpoint.Key, actor.Name)] = actual == "allowed" ? $"✅ {status}" : actual.StartsWith("403 ", StringComparison.Ordinal) ? $"⛔ {actual[4..]}" : $"❓ {actual}";
                if (actual != expected)
                {
                    mismatches.Add($"{actor.Name} {endpoint.Key}: expected {expected}, got {actual}");
                }
            }
        }

        using (var support = await SupportBrowserAsync())
        {
            foreach (var endpoint in endpoints.Where(endpoint => endpoint.Access.Count > 0))
            {
                var anonymous = endpoint.Access.All(access => access.Kind == EndpointAccessKind.Anonymous);
                if (anonymous && (endpoint.SupportAllowed || endpoint.Method is "GET" or "HEAD" || endpoint.Key == "POST /api/auth/visit"))
                {
                    // Not called: the allowed ones are the invite page's, signing out and signing in to support, some of which would end this browser's session,
                    // and /visit is there only in a visitor's own restaurant, which has no support sessions.
                    cells[(endpoint.Key, SupportSessionColumn)] = "anyone";
                    continue;
                }

                var permissions = endpoint.Access.Where(access => access.Kind == EndpointAccessKind.Permission).Select(access => access.Permission!).ToList();
                var expected = endpoint.SupportAllowed ? "allowed"
                    : endpoint.Method is not ("GET" or "HEAD") ? $"403 {ErrorCatalogue.SupportReadOnly.Code}"
                    : permissions.Count == 0 ? "403 staff only"
                    : permissions.FirstOrDefault(permission => !SupportAccess.Granted.Contains(permission)) is { } missing ? $"403 {missing}"
                    : "allowed";
                var (actual, status) = await CallAsync(support, endpoint);
                cells[(endpoint.Key, SupportSessionColumn)] = actual == "allowed" ? $"✅ {status}" : actual.StartsWith("403 ", StringComparison.Ordinal) ? $"⛔ {actual[4..]}" : $"❓ {actual}";
                if (actual != expected)
                {
                    mismatches.Add($"support session {endpoint.Key}: expected {expected}, got {actual}");
                }
            }
        }

        await WriteReportAsync(endpoints, cells);
        mismatches.ShouldBeEmpty();
        expectedCells.ShouldContain("allowed");
        expectedCells.ShouldContain("403 all stores");
        expectedCells.ShouldContain(cell => cell.StartsWith("403 ", StringComparison.Ordinal) && cell != "403 all stores");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The outcome (<c>allowed</c>, <c>401</c>, <c>403 {permission}</c>, ...) and the status code behind it.</summary>
    private static async Task<(string Outcome, int Status)> CallAsync(HttpClient browser, MatrixEndpoint endpoint)
    {
        using var request = new HttpRequestMessage(new HttpMethod(endpoint.Method), endpoint.SamplePath);
        if (endpoint.Method is "POST" or "PUT" or "PATCH")
        {
            request.Content = JsonContent.Create(new { });
        }

        using var response = await browser.SendAsync(request, Ct);
        var matched = response.Headers.TryGetValues(TestEndpointsStartupFilter.MatchedRouteHeader, out var routes) ? routes.Single() : null;
        var status = (int)response.StatusCode;
        if (matched != endpoint.Route || status >= 500)
        {
            return ($"unreached {status} from {matched ?? "no endpoint"}", status);
        }

        if (response.StatusCode is not (HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized))
        {
            return ("allowed", status);
        }

        var body = await response.Content.ReadAsStringAsync(Ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return ("401", status);
        }

        using var problem = JsonDocument.Parse(body);
        var code = problem.RootElement.GetProperty("code").GetString();
        return (code == ErrorCatalogue.PermissionDenied.Code
                ? problem.RootElement.TryGetProperty("permission", out var permission) ? $"403 {permission.GetString()}" : "403 staff only"
            : code == ErrorCatalogue.AllStoresRequired.Code ? "403 all stores"
            : $"{status} {code}", status);
    }

    private async Task WriteReportAsync(List<MatrixEndpoint> endpoints, Dictionary<(string Endpoint, string Actor), string> cells)
    {
        var report = new StringBuilder();
        report.AppendLine("# Permission matrix");
        report.AppendLine();
        report.AppendLine("Each tenant-host endpoint, called as each seeded role, a single-store Manager and a signed-out caller (D8.3 (6)). "
            + "✅ the caller gets past the access check, with the status the endpoint then answered (a 400 or 404 is the endpoint "
            + "refusing the empty sample request, not the access check); ⛔ refused with the permission it lacks, or 401 when "
            + "signed out. \"any staff\" endpoints have no role check and are called once, as the first role; \"anyone\" "
            + "endpoints have no access check. The support session holds the Platform Support set in every store; it can't "
            + "change anything (support.read_only) or use the staff's own account endpoints (staff only).");
        report.AppendLine();
        report.AppendLine(CultureInfo.InvariantCulture, $"| Endpoint | Needs | {string.Join(" | ", _actors.Select(actor => actor.Name))} | {SignedOutColumn} | {SupportSessionColumn} |");
        report.AppendLine(CultureInfo.InvariantCulture, $"| --- | --- | {string.Join(" | ", _actors.Select(_ => "---"))} | --- | --- |");
        foreach (var endpoint in endpoints.OrderBy(endpoint => endpoint.Route, StringComparer.Ordinal).ThenBy(endpoint => endpoint.Method, StringComparer.Ordinal))
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"| `{endpoint.Key}` | {endpoint.Needs} | {string.Join(" | ", _actors.Select(actor => cells[(endpoint.Key, actor.Name)]))} | {cells.GetValueOrDefault((endpoint.Key, SignedOutColumn), "undeclared")} | {cells.GetValueOrDefault((endpoint.Key, SupportSessionColumn), "undeclared")} |");
        }

        var path = Environment.GetEnvironmentVariable("PERMISSION_MATRIX_PATH") is { Length: > 0 } configured
            ? configured
            : Path.Combine(AppContext.BaseDirectory, "permission-matrix.md");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        await File.WriteAllTextAsync(path, report.ToString(), Ct);
    }

    private List<MatrixEndpoint> TenantHostEndpoints() =>
    [
        .. sql.Api.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<MethodInfo>()?.DeclaringType?.Assembly != typeof(PermissionMatrixTests).Assembly)
            .Where(endpoint => endpoint.RoutePattern.RawText is { } route
                && _tenantHostPrefixes.Any(prefix => route.StartsWith(prefix, StringComparison.Ordinal)))
            .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(method => new MatrixEndpoint(
                    method,
                    endpoint.RoutePattern.RawText!,
                    [.. endpoint.Metadata.GetOrderedMetadata<EndpointAccess>()],
                    endpoint.Metadata.GetMetadata<AllStoresRequired>() is not null,
                    endpoint.Metadata.GetMetadata<SupportSessionAllowed>() is not null))),
    ];

    /// <summary>A browser on the tenant's host in a support session, entered through the admin app's link.</summary>
    private async Task<HttpClient> SupportBrowserAsync()
    {
        var email = SignInRows.NewEmail("support");
        var adminId = await PlatformRows.AddStaffAsync(sql, email, _password);
        var (key, _) = await PlatformRows.AddMfaAsync(sql, adminId);
        using var admin = PlatformRows.Browser(sql.Api);
        await PlatformRows.SignedInAsync(admin, email, _password, SignInRows.CodeFor(key, DateTimeOffset.UtcNow));
        using var started = await admin.PostAsJsonAsync("/api/platform/support-sessions", new { tenantId = _tenant, reason = "Matrix" }, Ct);
        var session = (await started.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        using var handoff = await admin.PostAsync($"/api/platform/support-sessions/{session}/handoff", null, Ct);
        var url = new Uri((await handoff.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("url").GetString()!);

        var browser = SignInRows.Browser(sql.Api, _host);
        using var exchanged = await browser.PostAsJsonAsync("/api/auth/support", new { code = url.Fragment["#code=".Length..] }, Ct);
        exchanged.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return browser;
    }

    private async Task<Actor> AddActorAsync(Guid tenant, string name, RoleDefinition role, string? systemKey, bool allStores)
    {
        var email = SignInRows.NewEmail(new string([.. name.ToLowerInvariant().Where(char.IsAsciiLetter)]));
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        var membership = systemKey is null
            ? await SignInRows.AddMemberWithRoleAsync(sql, tenant, userId, null, [.. role.Permissions])
            : _actors.Any(actor => actor.SystemKey == systemKey)
                ? await AddMemberAsync(tenant, userId, await InviteRows.RoleIdAsync(sql, tenant, systemKey))
                : await SignInRows.AddMemberWithRoleAsync(sql, tenant, userId, systemKey);
        if (!allStores)
        {
            await InviteRows.LimitToFirstStoreAsync(sql, tenant, membership);
        }

        // This restaurant has no performance page, so nobody in it may run a comparison, whatever their role.
        return new Actor(name, email, systemKey, RolePermissions.Effective(systemKey, role.Permissions, hasPerformancePage: false), allStores);
    }

    private async Task<Guid> AddMemberAsync(Guid tenant, Guid userId, Guid roleId)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenant);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var membership = new Membership { RoleId = roleId, DisplayName = "Member", UserId = userId, AllStores = true };
        db.Memberships.Add(membership);
        await db.SaveChangesAsync(Ct);
        return membership.Id;
    }

    private sealed record Actor(string Name, string Email, string? SystemKey, IReadOnlySet<string> Permissions, bool AllStores);

    private sealed record MatrixEndpoint(string Method, string Route, IReadOnlyList<EndpointAccess> Access, bool AllStores, bool SupportAllowed)
    {
        public string Key => $"{Method} {Route}";

        // Route values only need to reach the access check, which runs before the endpoint reads them.
        public string SamplePath => System.Text.RegularExpressions.Regex.Replace(Route, @"\{[^}]+\}", Guid.Empty.ToString());

        public string Needs => Access.Any(access => access.Kind == EndpointAccessKind.Permission)
            ? string.Join(", ", Access.Where(access => access.Kind == EndpointAccessKind.Permission).Select(access => $"`{access.Permission}`"))
                + (AllStores ? " + all stores" : string.Empty)
            : Access.Any(access => access.Kind == EndpointAccessKind.SignedIn) ? "signed in" : "nothing";
    }
}
