using Demo.Platform.Tenancy;

namespace Demo.UnitTests.Tenancy;

public sealed class RequestHostTests
{
    private const string BaseDomain = "demo.localhost";

    [Theory]
    [InlineData("demo.localhost", HostKind.Landing, "demo.localhost")]
    [InlineData("DEMO.Localhost", HostKind.Landing, "demo.localhost")]
    [InlineData("demo.localhost.", HostKind.Landing, "demo.localhost")]
    [InlineData("admin.demo.localhost", HostKind.Platform, "admin.demo.localhost")]
    [InlineData("Admin.Demo.Localhost.", HostKind.Platform, "admin.demo.localhost")]
    [InlineData("acme.demo.localhost", HostKind.Tenant, "acme.demo.localhost")]
    [InlineData("ACME.demo.localhost.", HostKind.Tenant, "acme.demo.localhost")]
    [InlineData("order.acme-pizza.example", HostKind.Tenant, "order.acme-pizza.example")]
    [InlineData("admin.acme.demo.localhost", HostKind.Tenant, "admin.acme.demo.localhost")]
    [InlineData("demo.localhost.evil.example", HostKind.Tenant, "demo.localhost.evil.example")]
    [InlineData("xdemo.localhost", HostKind.Tenant, "xdemo.localhost")]
    [InlineData("", HostKind.Tenant, "")]
    [InlineData(null, HostKind.Tenant, "")]
    public void Classifies_the_host_against_the_base_domain(string? host, HostKind kind, string name)
    {
        RequestHost.Classify(host, BaseDomain).ShouldBe(new RequestHost(kind, name));
    }

    [Fact]
    public void Normalises_the_configured_base_domain_too()
    {
        RequestHost.Classify("admin.demo.localhost", "Demo.Localhost.").Kind.ShouldBe(HostKind.Platform);
    }
}
