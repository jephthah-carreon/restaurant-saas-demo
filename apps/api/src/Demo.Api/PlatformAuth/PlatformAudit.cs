using Demo.Data;
using Demo.Platform.Audit;
using Demo.Platform.Identity;

namespace Demo.Api.PlatformAuth;

/// <summary>How a platform session started, as its sign-in entry records it.</summary>
internal enum PlatformSignInMethod
{
    /// <summary>The password alone: a session that can only set MFA up.</summary>
    Password,
    Authenticator,
    RecoveryCode,

    /// <summary>A temporary demo admin (D1.2m).</summary>
    Demo,
}

/// <summary>
/// Platform staff in the audit log (D1.2l): they act as themselves, by platform account, on the platform chain, and each
/// session's start and end is an entry of its own.
/// </summary>
internal sealed class PlatformAudit(AuditContextHolder audit, IAuditWriter writer, DemoDbContext db)
{
    public const string EntityType = nameof(PlatformUser);

    public static AuditContext Actor(AuditContext request, Guid accountId, string displayName) => request with
    {
        ActorType = ActorType.PlatformStaff,
        ActorId = accountId,
        ActorName = displayName,
        UserId = null,
    };

    /// <summary>
    /// Records a sign-in, as the person who signed in. A browser that still had another session ends it first, and that
    /// session's end is recorded too; both entries go in one save.
    /// </summary>
    public Task SignedInAsync(PlatformUser user, PlatformSignInMethod method, CancellationToken cancellationToken)
    {
        if (audit.Current is { ActorType: not ActorType.Anonymous })
        {
            RecordEndOfCurrentSession();
        }

        var request = audit.Current as AuditContext
            ?? throw new InvalidOperationException("Recording a platform sign-in needs the request's audit context.");
        audit.SignedIn(Actor(request, user.Id, user.DisplayName));
        return writer.WriteAsync(Entry("platform.signed_in", user.Id, new { Method = MethodName(method) }), cancellationToken);
    }

    /// <summary>Adds the sign-out to the scope's next save, so it goes in with the change that ends the session.</summary>
    public void RecordSignedOut(PlatformUser user) => writer.Record(Entry("platform.signed_out", user.Id));

    /// <summary>Adds the account's new authenticator app to the scope's next save, which turns it on.</summary>
    public void RecordMfaAdded(PlatformUser user) =>
        writer.Record(Entry("platform.mfa_method_added", user.Id, new { Method = MethodName(PlatformSignInMethod.Authenticator) }));

    /// <summary>Records and saves the sign-out on its own, for when the change that ends the session couldn't be saved.</summary>
    public Task SignedOutAsync(PlatformUser user, CancellationToken cancellationToken) =>
        writer.WriteAsync(Entry("platform.signed_out", user.Id), cancellationToken);

    /// <summary>
    /// The password step of a two-factor sign-in replaces any session this browser had: that session's end is recorded,
    /// and the request goes on anonymously until the second factor is given.
    /// </summary>
    public async Task EndCurrentSessionAsync(CancellationToken cancellationToken)
    {
        if (audit.Current is { ActorType: ActorType.PlatformStaff })
        {
            RecordEndOfCurrentSession();
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private void RecordEndOfCurrentSession()
    {
        if (audit.Current is { ActorType: ActorType.PlatformStaff, ActorId: { } previous })
        {
            writer.Record(Entry("platform.signed_out", previous));
        }

        audit.SignedOut();
    }

    private static AuditIntent Entry(string action, Guid accountId, object? details = null) =>
        new(action, EntityType, accountId.ToString("D"), Details: details);

    private static string MethodName(PlatformSignInMethod method) => method switch
    {
        PlatformSignInMethod.Password => "password",
        PlatformSignInMethod.Authenticator => "authenticator",
        PlatformSignInMethod.RecoveryCode => "recovery_code",
        PlatformSignInMethod.Demo => "demo",
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, null),
    };
}
