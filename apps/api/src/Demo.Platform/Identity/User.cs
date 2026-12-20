using Demo.Platform.Data;
using Microsoft.AspNetCore.Identity;

namespace Demo.Platform.Identity;

/// <summary>
/// One account per person, shared by every tenant the person belongs to. Not tenant-owned: tenant code reaches an
/// account only through a <see cref="Access.Membership"/>.
/// </summary>
public sealed class User : IdentityUser<Guid>, IHasStandardColumns
{
    /// <summary>A seeded demo account, which some account actions skip.</summary>
    public bool IsDemoPersona { get; set; }

    /// <summary>The lockout end of a lock by platform staff, which only staff end; failed sign-ins lock for minutes.</summary>
    public static DateTimeOffset StaffLockEnd => DateTimeOffset.MaxValue;

    public bool IsLockedByStaff => LockoutEnd == StaffLockEnd;

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
