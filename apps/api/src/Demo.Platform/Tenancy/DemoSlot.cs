namespace Demo.Platform.Tenancy;

/// <summary>
/// One of the demo's fixed places for a visitor's own restaurant (D10.2): <c>demo-01</c> to <c>demo-20</c>, added by a
/// migration. The slug is the tenant's, so its host names are known in advance.
/// </summary>
public sealed class DemoSlot
{
    /// <summary>The lock that claiming and releasing places take in turn.</summary>
    public const string LockName = "demo-slots";

    /// <summary>How long a restaurant keeps its place at most.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    /// <summary>How long a restaurant keeps its place while nobody uses it.</summary>
    public static readonly TimeSpan IdleLifetime = TimeSpan.FromHours(2);

    public required string Slug { get; init; }

    /// <summary>The restaurant that has the place; <see langword="null"/> while it is free.</summary>
    public Guid? TenantId { get; set; }

    public DateTime? ClaimedAtUtc { get; set; }

    /// <summary>When its visitor was last there, to within a few minutes.</summary>
    public DateTime? LastUsedAtUtc { get; set; }

    /// <summary>When the last restaurant left it. The place that has been free longest is given first.</summary>
    public DateTime? ReleasedAtUtc { get; set; }
}
