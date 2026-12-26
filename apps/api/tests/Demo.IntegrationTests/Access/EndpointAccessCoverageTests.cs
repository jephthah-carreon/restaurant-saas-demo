using System.Security.Claims;
using System.Text.RegularExpressions;
using Demo.Api.Access;
using Demo.Api.PlatformAuth;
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
    public void Every_endpoint_keeps_the_access_written_down_for_it()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Access", "endpoint-access.txt");
        var written = File.ReadAllLines(path);
        var now = ApiEndpoints().Select(DescribeAccess).Order(StringComparer.Ordinal).ToList();

        now.Except(written).ShouldBeEmpty("New or changed. If that is meant, write these lines in Access/endpoint-access.txt.");
        written.Except(now).ShouldBeEmpty("Gone or changed. If that is meant, take these lines out of Access/endpoint-access.txt.");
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

    [Fact]
    public void Anonymous_access_is_never_combined_with_another_declaration()
    {
        ApiEndpoints()
            .Where(endpoint => endpoint.Metadata.GetOrderedMetadata<EndpointAccess>() is var declared
                && declared.Any(access => access.Kind == EndpointAccessKind.Anonymous)
                && (declared.Count > 1 || endpoint.Metadata.GetMetadata<AllStoresRequired>() is not null))
            .Select(Describe)
            .ShouldBeEmpty("An anonymous caller would skip the group's check.");
    }

    [Fact]
    public async Task The_default_policy_refuses_a_platform_session_that_still_has_to_set_mfa_up()
    {
        var authorization = factory.Services.GetRequiredService<IAuthorizationService>();
        var policy = await factory.Services.GetRequiredService<IAuthorizationPolicyProvider>().GetDefaultPolicyAsync();
        ClaimsPrincipal Signed(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

        (await authorization.AuthorizeAsync(Signed(new Claim(PlatformClaimTypes.MfaSetup, Demo.Api.Auth.MfaSetupPolicy.RequiredValue)), null, policy))
            .Succeeded.ShouldBeFalse();
        (await authorization.AuthorizeAsync(Signed(new Claim(ClaimTypes.Name, "staff")), null, policy)).Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void Every_signed_in_platform_endpoint_names_a_platform_policy()
    {
        string[] platformPolicies = [PlatformAuthentication.StaffPolicy, PlatformAuthentication.SetupAllowedPolicy];
        var platform = ApiEndpoints().Where(endpoint => endpoint.RoutePattern.RawText!.StartsWith("/api/platform/", StringComparison.Ordinal)).ToList();

        platform.ShouldNotBeEmpty();
        platform
            .Where(endpoint => endpoint.Metadata.GetMetadata<EndpointAccess>()?.Kind != EndpointAccessKind.Anonymous)
            .Where(endpoint => !endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(data => platformPolicies.Contains(data.Policy)))
            .Select(Describe)
            .ShouldBeEmpty();
    }

    private IEnumerable<RouteEndpoint> ApiEndpoints() => factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
        .OfType<RouteEndpoint>()
        .Where(endpoint => endpoint.RoutePattern.RawText is { } route
            && (route.StartsWith("/api/", StringComparison.Ordinal) || route.StartsWith("/hubs/", StringComparison.Ordinal)))
        .Where(endpoint => !endpoint.RoutePattern.RawText!.StartsWith("/api/openapi", StringComparison.Ordinal))
        .Where(endpoint => !TestRoute().IsMatch(endpoint.RoutePattern.RawText!));

    [GeneratedRegex(@"^/api/[a-z]+(/\{storeSlug\})?/test/")]
    private static partial Regex TestRoute();

    private static string DescribeAccess(RouteEndpoint endpoint)
    {
        var rules = endpoint.Metadata.GetOrderedMetadata<EndpointAccess>().Select(access => access.Permission ?? access.Kind.ToString())
            .Concat(endpoint.Metadata.GetMetadata<AllStoresRequired>() is null ? [] : ["every store"])
            .Concat(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(data => data.Policy!).Where(policy => policy is not null).Distinct())
            .Distinct();
        return $"{Describe(endpoint)}: {string.Join(", ", rules)}".TrimStart();
    }

    private static string Describe(RouteEndpoint endpoint) =>
        $"{string.Join(",", endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])} {endpoint.RoutePattern.RawText}";
}
