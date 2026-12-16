using Demo.Platform.Data;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;

namespace Demo.Platform.Access;

/// <summary>
/// A person's place in one tenant: the staff record that orders and the audit log point at. Removing someone archives
/// the row, so their name and history stay; adding them back restores it.
/// </summary>
public sealed class Membership : IHasStandardColumns, ITenantOwned, IArchivable
{
    public const int MaxDemoPersonaKeyLength = 32;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>The account that signs in as this member; <see langword="null"/> for staff without an account.</summary>
    public Guid? UserId { get; set; }

    public Guid RoleId { get; set; }

    /// <summary>
    /// The name shown for this member in the tenant, kept on orders and as the actor's name in the audit log. Personal
    /// data: a change to it is audited as changed, without the names (D9.5 (3)).
    /// </summary>
    [PersonalData]
    public required string DisplayName { get; set; }

    /// <summary>Whether the member works in every store; otherwise only in the stores listed in <see cref="MembershipStore"/>.</summary>
    public bool AllStores { get; set; }

    /// <summary>
    /// The fixed key a demo persona signs in by, such as <c>owner</c> (D7.2 (3)); unique in the tenant and
    /// <see langword="null"/> for every other member.
    /// </summary>
    public string? DemoPersonaKey { get; set; }

    public DateTime? ArchivedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
