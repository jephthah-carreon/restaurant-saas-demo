namespace Demo.Platform.Support;

/// <summary>How a support session ended (D1.2l).</summary>
public enum SupportSessionEnd
{
    /// <summary>Its admin ended it, or signed out.</summary>
    Manual,

    /// <summary>It reached <see cref="SupportSession.Absolute"/>.</summary>
    TimeLimit,

    /// <summary>It went unused for <see cref="SupportSession.Idle"/>.</summary>
    Idle,

    /// <summary>Someone else ended it, or its admin or tenant was suspended.</summary>
    Revoked,
}

/// <summary>
/// One visit by platform staff to a tenant's back office (D1.2i–D1.2k): who, where, why and until when. An admin has at
/// most one open. The limits hold from the moment they are reached; <see cref="EndedAtUtc"/> can be written a little later.
/// </summary>
public sealed class SupportSession
{
    public const int MaxReasonLength = 500;

    /// <summary>How long a handoff code opens the session on the tenant's host.</summary>
    public static readonly TimeSpan HandoffLifetime = TimeSpan.FromSeconds(60);

    /// <summary>The longest a session lasts; there is no renewal, only a new session with a new reason.</summary>
    public static readonly TimeSpan Absolute = TimeSpan.FromMinutes(60);

    /// <summary>A session ends after this long without a request.</summary>
    public static readonly TimeSpan Idle = TimeSpan.FromMinutes(15);

    public Guid Id { get; init; }

    public required Guid PlatformUserId { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The admin's name when the session started; the tenant host can't read platform accounts.</summary>
    public required string AdminName { get; init; }

    /// <summary>Why the admin started it, in their words; the tenant sees it.</summary>
    public required string Reason { get; init; }

    public required DateTime StartedAtUtc { get; init; }

    public required DateTime LastSeenAtUtc { get; set; }

    public required DateTime ExpiresAtUtc { get; init; }

    /// <summary>When it ended; <see langword="null"/> while it's open or its end isn't written yet.</summary>
    public DateTime? EndedAtUtc { get; private set; }

    public SupportSessionEnd? EndedBy { get; private set; }

    /// <summary>The SHA-256 of the one-time code that opens the session on the tenant's host; cleared when it's used.</summary>
    public byte[]? HandoffCodeHash { get; private set; }

    public DateTime? HandoffExpiresAtUtc { get; private set; }

    /// <summary>When its admin allowed changes (D1.2i); <see langword="null"/> while the session is read-only.</summary>
    public DateTime? ChangesAllowedAtUtc { get; private set; }

    public static SupportSession Start(Guid platformUserId, Guid tenantId, string adminName, string reason, DateTime now) => new()
    {
        PlatformUserId = platformUserId,
        TenantId = tenantId,
        AdminName = adminName,
        Reason = reason,
        StartedAtUtc = now,
        LastSeenAtUtc = now,
        ExpiresAtUtc = now + Absolute,
    };

    /// <summary>The first limit the session has reached by <paramref name="now"/>, and when; <see langword="null"/> within its limits.</summary>
    public (SupportSessionEnd Limit, DateTime At)? LimitReached(DateTime now)
    {
        var idleAt = LastSeenAtUtc + Idle;
        var (limit, at) = idleAt < ExpiresAtUtc
            ? (SupportSessionEnd.Idle, idleAt)
            : (SupportSessionEnd.TimeLimit, ExpiresAtUtc);
        return now >= at ? (limit, at) : null;
    }

    /// <summary>Lets the session make changes for the rest of its life; <see langword="false"/> when they were already allowed.</summary>
    public bool AllowChanges(DateTime now)
    {
        if (ChangesAllowedAtUtc is not null)
        {
            return false;
        }

        ChangesAllowedAtUtc = now;
        return true;
    }

    /// <summary>Replaces any earlier handoff code with this one, for <see cref="HandoffLifetime"/>.</summary>
    public void IssueHandoff(byte[] codeHash, DateTime now)
    {
        HandoffCodeHash = codeHash;
        HandoffExpiresAtUtc = now + HandoffLifetime;
    }

    /// <summary>
    /// Ends an open session. One that had already reached a limit ended then, whatever <paramref name="how"/> says.
    /// </summary>
    /// <exception cref="InvalidOperationException">The session has already ended.</exception>
    public void End(SupportSessionEnd how, DateTime now)
    {
        if (EndedAtUtc is not null)
        {
            throw new InvalidOperationException("The support session has already ended.");
        }

        (EndedBy, EndedAtUtc) = LimitReached(now) ?? (how, now);
    }
}
