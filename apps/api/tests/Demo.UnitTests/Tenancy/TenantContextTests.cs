using Demo.Platform.Tenancy;

namespace Demo.UnitTests.Tenancy;

public sealed class TenantContextTests
{
    private static readonly Guid _tenantA = Guid.NewGuid();
    private static readonly Guid _tenantB = Guid.NewGuid();

    [Fact]
    public void A_new_scope_has_no_tenant()
    {
        new TenantContext().TenantId.ShouldBeNull();
    }

    [Fact]
    public void Use_sets_the_tenant()
    {
        var context = new TenantContext();

        context.Use(_tenantA);

        context.TenantId.ShouldBe(_tenantA);
    }

    [Fact]
    public void Using_the_same_tenant_again_is_allowed()
    {
        var context = new TenantContext();
        context.Use(_tenantA);

        context.Use(_tenantA);

        context.TenantId.ShouldBe(_tenantA);
    }

    [Fact]
    public void Switching_to_another_tenant_throws_and_keeps_the_first()
    {
        var context = new TenantContext();
        context.Use(_tenantA);

        Should.Throw<InvalidOperationException>(() => context.Use(_tenantB));

        context.TenantId.ShouldBe(_tenantA);
    }

    [Fact]
    public void An_empty_tenant_id_is_refused()
    {
        var context = new TenantContext();

        Should.Throw<ArgumentException>(() => context.Use(Guid.Empty));

        context.TenantId.ShouldBeNull();
    }
}
