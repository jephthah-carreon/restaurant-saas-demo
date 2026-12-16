using System.Text.RegularExpressions;
using Demo.Api.Access;
using Demo.IntegrationTests.Hosting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Access;

/// <summary>
/// D8.3 (1): every API endpoint declares a permission, "any signed-in staff" or anonymous. A missing declaration fails
/// this test, and so the build in CI.
/// </summary>
public sealed partial class EndpointAccessCoverageTests(ApiFactory factory)
{
    [Fact]
    public void Every_api_endpoint_declares_its_access()
    {
        var undeclared = ApiEndpoints()
            .Where(endpoint => endpoint.Metadata.GetMetadata<EndpointAccess>() is null)
            .Select(Describe)
            .ToList();

        undeclared.ShouldBeEmpty();
    }

    [Fact]
    public void The_api_has_endpoints_of_each_kind_to_check()
    {
        var kinds = ApiEndpoints().Select(endpoint => endpoint.Metadata.GetMetadata<EndpointAccess>()?.Kind).ToHashSet();

        kinds.IsSupersetOf([EndpointAccessKind.Permission, EndpointAccessKind.SignedIn, EndpointAccessKind.Anonymous]).ShouldBeTrue();
    }

    [Fact]
    public void Every_declared_permission_is_in_the_catalogue()
    {
        ApiEndpoints()
            .Select(endpoint => endpoint.Metadata.GetMetadata<EndpointAccess>())
            .Where(access => access?.Kind == EndpointAccessKind.Permission)
            .ShouldAllBe(access => Demo.Platform.Access.PermissionCatalogue.Contains(access!.Permission!));
    }

    [Fact]
    public void Only_anonymous_endpoints_skip_authorization()
    {
        ApiEndpoints()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Where(endpoint => endpoint.Metadata.GetMetadata<EndpointAccess>()?.Kind != EndpointAccessKind.Anonymous)
            .Select(Describe)
            .ShouldBeEmpty();
    }

    private IEnumerable<RouteEndpoint> ApiEndpoints() => factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
        .OfType<RouteEndpoint>()
        .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true)
        .Where(endpoint => !endpoint.RoutePattern.RawText!.StartsWith("/api/openapi", StringComparison.Ordinal))
        .Where(endpoint => !TestRoute().IsMatch(endpoint.RoutePattern.RawText!));

    [GeneratedRegex(@"^/api/[a-z]+(/\{storeSlug\})?/test/")]
    private static partial Regex TestRoute();

    private static string Describe(RouteEndpoint endpoint) =>
        $"{string.Join(",", endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])} {endpoint.RoutePattern.RawText}";
}
