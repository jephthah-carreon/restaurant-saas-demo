using Demo.Platform.Tenancy;

namespace Demo.Platform.Identity;

/// <summary>
/// One sign-in on a tenant host. The cookie carries its <see cref="Id"/>, and every request checks the row, so revoking it
/// signs the browser out at once. The system writes these rows, so they have no standard columns.
/// </summary>
public sealed class UserSession : ITenantOwned
{
    public const int MaxDeviceLength = 100;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>The member signed in; their account is the membership's.</summary>
    public Guid MembershipId { get; init; }

    /// <summary>The browser and system the sign-in came from, such as "Chrome on Windows".</summary>
    public required string Device { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    /// <summary>When the session last made a request, written at most every few minutes.</summary>
    public DateTime LastSeenAtUtc { get; set; }

    /// <summary>The absolute end of the session, however active it stays.</summary>
    public DateTime ExpiresAtUtc { get; init; }

    public DateTime? RevokedAtUtc { get; set; }
}
