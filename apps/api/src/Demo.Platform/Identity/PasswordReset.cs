using Demo.Platform.Tenancy;

namespace Demo.Platform.Identity;

/// <summary>
/// A password-reset link (D7.4 (3)): requested on one tenant host and only usable there, valid for
/// <see cref="AccountTokens.PasswordResetLifetime"/>, single use, stored hashed. Tenant-owned, so row-level security
/// keeps a link to its own restaurant's host. The system writes these rows.
/// </summary>
public sealed class PasswordReset : ITenantOwned
{
    public Guid Id { get; init; }

    public Guid UserId { get; init; }

    /// <summary>The tenant whose host the reset was requested on; the link works only there.</summary>
    public Guid TenantId { get; init; }

    public required byte[] TokenHash { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime ExpiresAtUtc { get; init; }

    public DateTime? UsedAtUtc { get; set; }
}
