using Demo.Platform.Support;

namespace Demo.UnitTests.Support;

public sealed class SupportSessionTests
{
    private static readonly DateTime _start = new(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(14, 59)]
    [InlineData(0, 0)]
    public void A_session_is_within_its_limits_until_15_minutes_without_use(int minutes, int seconds) =>
        New().LimitReached(_start + new TimeSpan(0, minutes, seconds)).ShouldBeNull();

    [Fact]
    public void Fifteen_minutes_without_use_reaches_the_idle_limit() =>
        New().LimitReached(_start.AddMinutes(20)).ShouldBe((SupportSessionEnd.Idle, _start.AddMinutes(15)));

    [Fact]
    public void Use_moves_the_idle_limit_but_not_the_60_minutes()
    {
        var session = New();
        session.LastSeenAtUtc = _start.AddMinutes(50);

        session.LimitReached(_start.AddMinutes(59)).ShouldBeNull();
        session.LimitReached(_start.AddMinutes(60)).ShouldBe((SupportSessionEnd.TimeLimit, _start.AddMinutes(60)));
    }

    [Fact]
    public void Ending_a_session_records_how_and_when()
    {
        var session = New();

        session.End(SupportSessionEnd.Manual, _start.AddMinutes(3));

        (session.EndedBy, session.EndedAtUtc).ShouldBe((SupportSessionEnd.Manual, _start.AddMinutes(3)));
    }

    [Fact]
    public void A_session_past_a_limit_ended_at_that_limit_whoever_ends_it()
    {
        var session = New();

        session.End(SupportSessionEnd.Revoked, _start.AddMinutes(40));

        (session.EndedBy, session.EndedAtUtc).ShouldBe((SupportSessionEnd.Idle, _start.AddMinutes(15)));
    }

    [Fact]
    public void An_ended_session_cant_end_again()
    {
        var session = New();
        session.End(SupportSessionEnd.Manual, _start);

        Should.Throw<InvalidOperationException>(() => session.End(SupportSessionEnd.Manual, _start));
    }

    [Fact]
    public void Changes_are_allowed_once_and_stay_allowed()
    {
        var session = New();

        session.AllowChanges(_start.AddMinutes(5)).ShouldBeTrue();
        session.AllowChanges(_start.AddMinutes(9)).ShouldBeFalse();

        session.ChangesAllowedAtUtc.ShouldBe(_start.AddMinutes(5));
    }

    [Fact]
    public void A_notice_needs_an_ended_session() =>
        Should.Throw<InvalidOperationException>(() => TenantNotice.ForEnded(New(), _start));

    [Fact]
    public void The_notice_of_an_ended_session_says_who_why_when_how_and_whether_it_could_change_things()
    {
        var session = New();
        session.AllowChanges(_start.AddMinutes(5));
        session.End(SupportSessionEnd.Manual, _start.AddMinutes(10));

        var notice = TenantNotice.ForEnded(session, _start.AddMinutes(11));

        notice.ShouldSatisfyAllConditions(
            () => notice.Kind.ShouldBe(TenantNotice.SupportSessionEnded),
            () => notice.TenantId.ShouldBe(session.TenantId),
            () => notice.SupportSessionId.ShouldBe(session.Id),
            () => notice.AdminName.ShouldBe(session.AdminName),
            () => notice.Reason.ShouldBe(session.Reason),
            () => notice.StartedAtUtc.ShouldBe(_start),
            () => notice.EndedAtUtc.ShouldBe(_start.AddMinutes(10)),
            () => notice.EndedBy.ShouldBe(SupportSessionEnd.Manual),
            () => notice.ChangesAllowed.ShouldBeTrue(),
            () => notice.ReadAtUtc.ShouldBeNull());
    }

    [Fact]
    public void A_new_handoff_code_replaces_the_last_and_works_for_60_seconds()
    {
        var session = New();
        session.IssueHandoff([1], _start);

        session.IssueHandoff([2], _start.AddSeconds(10));

        session.HandoffCodeHash.ShouldBe([(byte)2]);
        session.HandoffExpiresAtUtc.ShouldBe(_start.AddSeconds(70));
    }

    private static SupportSession New() => SupportSession.Start(Guid.NewGuid(), Guid.NewGuid(), "Avery", "Ticket 1042", _start);
}
