using Demo.Api.Configuration;
using Demo.Api.Tenancy;
using Demo.Api.VisitorRestaurants;
using Demo.Data.Connections;
using Demo.Data.Tenancy;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Demo.IntegrationTests.Tenancy;

/// <summary>
/// Hosts the test server can't send: it reads <c>HttpRequest.Host</c> itself, which decodes punycode and throws on a
/// malformed label.
/// </summary>
public sealed class HostResolutionMiddlewareTests
{
    private readonly RecordingLookup _lookup = new();
    private readonly DatabaseLoginContext _login = new();

    [Theory]
    [InlineData("xn--.demo.localhost")]
    [InlineData("xn--zz.demo.localhost")]
    [InlineData("xn--a-.demo.localhost")]
    public async Task A_host_with_malformed_punycode_is_unknown(string host)
    {
        var context = await InvokeAsync(host, HostKind.Tenant);

        context.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        _lookup.Hosts.ShouldBe([host]);
    }

    [Theory]
    [InlineData("xn--caf-dma.demo.localhost")]
    [InlineData("XN--CAF-DMA.demo.localhost:8443")]
    public async Task A_punycode_host_is_looked_up_in_its_lower_case_ascii_form(string host)
    {
        var context = await InvokeAsync(host, HostKind.Tenant);

        context.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        _lookup.Hosts.ShouldBe(["xn--caf-dma.demo.localhost"]);
    }

    [Theory]
    [InlineData("admin.demo.localhost", HostKind.Platform, DatabaseLogin.Platform)]
    [InlineData("xn--caf-dma.demo.localhost", HostKind.Tenant, DatabaseLogin.App)]
    [InlineData("demo.localhost", HostKind.Landing, DatabaseLogin.App)]
    [InlineData("admin.demo.localhost", HostKind.Tenant, DatabaseLogin.Platform)]
    [InlineData("admin.demo.localhost", null, DatabaseLogin.Platform)]
    [InlineData("xn--caf-dma.demo.localhost", null, DatabaseLogin.App)]
    public async Task Every_request_on_the_admin_host_uses_the_platform_login(string host, HostKind? required, DatabaseLogin expected)
    {
        await InvokeAsync(host, required);

        _login.Login.ShouldBe(expected);
    }

    private async Task<HttpContext> InvokeAsync(string host, HostKind? required)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Host = host;
        if (required is { } kind)
        {
            context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new HostRequirement(kind)), "test"));
        }

        var middleware = new HostResolutionMiddleware(
            _ => Task.CompletedTask, Options.Create(new AppOptions { BaseDomain = "demo.localhost" }));

        await using var services = new ServiceCollection().BuildServiceProvider();
        var passes = new VisitorPasses(new EphemeralDataProtectionProvider(), TimeProvider.System);
        var use = new VisitorRestaurantUse(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, NullLogger<VisitorRestaurantUse>.Instance);
        await middleware.InvokeAsync(context, _lookup, new TenantContext(), _login, passes, use);
        return context;
    }

    private sealed class RecordingLookup : ITenantHostLookup
    {
        public static readonly Guid Tenant = Guid.NewGuid();

        public List<string> Hosts { get; } = [];

        public ValueTask<HostTenant?> FindTenantAsync(string host, CancellationToken cancellationToken)
        {
            Hosts.Add(host);
            return ValueTask.FromResult(host == "xn--caf-dma.demo.localhost" ? new HostTenant(Tenant, IsPrivate: false) : null);
        }

        public ValueTask ForgetTenantAsync(Guid tenantId, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask ForgetHostAsync(string host, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }
}
