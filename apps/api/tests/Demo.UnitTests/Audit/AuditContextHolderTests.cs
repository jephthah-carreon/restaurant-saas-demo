using Demo.Platform.Audit;

namespace Demo.UnitTests.Audit;

public sealed class AuditContextHolderTests
{
    private static readonly AuditContext _anonymous = new(ActorType.Anonymous, null, "Anonymous", IpAddress: "203.0.113.9");
    private static readonly AuditContext _staff = new(ActorType.PlatformStaff, Guid.NewGuid(), "Avery Staff", IpAddress: "203.0.113.9");

    [Fact]
    public void Signing_in_replaces_an_anonymous_actor()
    {
        var holder = new AuditContextHolder();
        holder.Use(_anonymous);

        holder.SignedIn(_staff);

        holder.Current.ShouldBe(_staff);
    }

    [Fact]
    public void Signing_in_without_an_audit_context_fails_closed()
    {
        var holder = new AuditContextHolder();

        Should.Throw<InvalidOperationException>(() => holder.SignedIn(_staff));
        holder.Current.ShouldBeNull();
    }

    [Fact]
    public void Signing_out_keeps_where_the_request_came_from_and_lets_someone_else_sign_in()
    {
        var holder = new AuditContextHolder();
        holder.Use(_staff with { DemoSessionId = Guid.NewGuid(), UserId = Guid.NewGuid() });
        var other = _staff with { ActorId = Guid.NewGuid(), ActorName = "Blake Staff" };

        holder.SignedOut();
        var between = holder.Current;
        holder.SignedIn(other);

        between.ShouldBe(_anonymous);
        holder.Current.ShouldBe(other);
    }

    [Theory]
    [InlineData(ActorType.Anonymous)]
    [InlineData(ActorType.System)]
    public void Only_a_signed_in_person_can_sign_out(ActorType actor)
    {
        var holder = new AuditContextHolder();
        holder.Use(_anonymous with { ActorType = actor });

        Should.Throw<InvalidOperationException>(holder.SignedOut);
    }

    [Fact]
    public void An_identified_actor_cannot_be_replaced_by_signing_in()
    {
        var holder = new AuditContextHolder();
        holder.Use(_staff);

        Should.Throw<InvalidOperationException>(() => holder.SignedIn(_staff with { ActorId = Guid.NewGuid() }));
        holder.Current.ShouldBe(_staff);
    }

    [Fact]
    public void Signing_in_needs_an_identified_actor()
    {
        var holder = new AuditContextHolder();
        holder.Use(_anonymous);

        Should.Throw<ArgumentException>(() => holder.SignedIn(_anonymous));
    }
}
