using Demo.Platform.Data;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;

namespace Demo.Platform.Access;

/// <summary>
/// An invitation to join a tenant as the <see cref="MembershipId"/> it was made for (D7.4 (2)): single use, valid for
/// <see cref="Identity.AccountTokens.InviteLifetime"/>, stored hashed and tied to <see cref="Email"/>. Every staff
/// account starts from one. Removing the member ends the invite with it.
/// </summary>
public sealed class Invite : IHasStandardColumns, ITenantOwned
{
    public const int MaxEmailLength = 256;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>The member the invite fills in; it has no account until the invite is accepted.</summary>
    public Guid MembershipId { get; init; }

    [PersonalData]
    public required string Email { get; init; }

    /// <summary>The email as Identity normalises it, to match accounts and open invites.</summary>
    [PersonalData]
    public required string NormalizedEmail { get; init; }

    /// <summary>A secret's hash: audited as set, without its value.</summary>
    [PersonalData]
    public required byte[] TokenHash { get; init; }

    public DateTime ExpiresAtUtc { get; init; }

    public DateTime? AcceptedAtUtc { get; set; }

    public DateTime? RevokedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public bool IsOpen(DateTime nowUtc) => AcceptedAtUtc is null && RevokedAtUtc is null && ExpiresAtUtc > nowUtc;
}
