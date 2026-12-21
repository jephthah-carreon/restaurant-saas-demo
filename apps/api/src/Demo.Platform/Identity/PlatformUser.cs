using Demo.Platform.Data;
using Microsoft.AspNetCore.Identity;

namespace Demo.Platform.Identity;

/// <summary>
/// A platform staff account, signed in only on the admin host. Kept apart from tenant accounts (<see cref="User"/>) in
/// its own table, so a tenant account can never be made platform staff (D1.2c).
/// </summary>
public sealed class PlatformUser : IdentityUser<Guid>, IHasStandardColumns
{
    public const int MaxDisplayNameLength = 100;

    public required string DisplayName { get; set; }

    /// <summary>A temporary identity for one visitor's demo sign-in (D1.2m), deleted 24 hours after it was made.</summary>
    public bool IsDemo { get; set; }

    /// <summary>Suspended by another member of staff, who alone can undo it; failed sign-ins lock for minutes.</summary>
    public bool IsSuspended => LockoutEnd == User.StaffLockEnd;

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
