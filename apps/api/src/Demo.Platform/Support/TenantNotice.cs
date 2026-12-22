namespace Demo.Platform.Support;

/// <summary>
/// Something the restaurant's Owner is told about in the back office (D1.2j): for now, that a support session ended,
/// with who, why, when and how. The changes it made are read from the audit log, by session, when the notice is shown.
/// </summary>
public sealed class TenantNotice
{
    public const string SupportSessionEnded = "support_session_ended";

    public Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Kind { get; init; }

    public required Guid SupportSessionId { get; init; }

    public required string AdminName { get; init; }

    public required string Reason { get; init; }

    public required DateTime StartedAtUtc { get; init; }

    public required DateTime EndedAtUtc { get; init; }

    public required SupportSessionEnd EndedBy { get; init; }

    public required bool ChangesAllowed { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    /// <summary>When someone who reads the audit log dismissed it.</summary>
    public DateTime? ReadAtUtc { get; private set; }

    /// <summary>The notice for a session that has just ended.</summary>
    /// <exception cref="InvalidOperationException">The session hasn't ended.</exception>
    public static TenantNotice ForEnded(SupportSession session, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.EndedAtUtc is not { } endedAt || session.EndedBy is not { } endedBy)
        {
            throw new InvalidOperationException("A notice is for a support session that has ended.");
        }

        return new TenantNotice
        {
            TenantId = session.TenantId,
            Kind = SupportSessionEnded,
            SupportSessionId = session.Id,
            AdminName = session.AdminName,
            Reason = session.Reason,
            StartedAtUtc = session.StartedAtUtc,
            EndedAtUtc = endedAt,
            EndedBy = endedBy,
            ChangesAllowed = session.ChangesAllowedAtUtc is not null,
            CreatedAtUtc = now,
        };
    }
}
