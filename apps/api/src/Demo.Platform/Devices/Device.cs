using Demo.Platform.Access;
using Demo.Platform.Data;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;

namespace Demo.Platform.Devices;

/// <summary>The kind of in-store device (D1.12b): the POS and kiosk apps aren't built in v1, but their records are.</summary>
public enum DeviceType
{
    Pos,
    Kiosk,
}

/// <summary>Where a device is in its life: waiting to pair, in use, or switched off.</summary>
public enum DeviceStatus
{
    Unpaired,
    Active,
    Disabled,
}

/// <summary>A POS terminal or kiosk at one of a tenant's stores (D1.12d).</summary>
public sealed class Device : IHasStandardColumns, ITenantOwned, IStoreOwned
{
    public const int MaxNameLength = 100;

    public const int MaxReaderIdLength = 64;

    public const int DefaultIdleResetSeconds = 90;

    public const int MinIdleResetSeconds = 15;

    public const int MaxIdleResetSeconds = 600;

    /// <summary>How long a pairing code works.</summary>
    public static readonly TimeSpan PairingCodeLifetime = TimeSpan.FromMinutes(15);

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid StoreId { get; init; }

    public DeviceType Type { get; init; }

    public required string Name { get; set; }

    public DeviceStatus Status { get; set; } = DeviceStatus.Unpaired;

    /// <summary>The SHA-256 of the current pairing code, which is shown once and never kept. A secret's hash: audited as set, without its value.</summary>
    [PersonalData]
    public byte[]? PairingCodeHash { get; set; }

    public DateTime? PairingCodeExpiresAtUtc { get; set; }

    /// <summary>The card reader linked to the device, such as a Stripe Terminal reader id.</summary>
    public string? ReaderId { get; set; }

    public DateTime? LastSeenAtUtc { get; set; }

    /// <summary>POS: whether the terminal takes cash.</summary>
    public bool AllowCash { get; set; } = true;

    /// <summary>Kiosk: seconds without a touch before it starts over.</summary>
    public int IdleResetSeconds { get; set; } = DefaultIdleResetSeconds;

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>Gives the device a new pairing code until <paramref name="expiresAtUtc"/>, and waits for it to pair again.</summary>
    public void IssuePairingCode(byte[] codeHash, DateTime expiresAtUtc)
    {
        PairingCodeHash = codeHash;
        PairingCodeExpiresAtUtc = expiresAtUtc;
        Status = DeviceStatus.Unpaired;
    }

    /// <summary>Switches the device off; any unused pairing code stops working.</summary>
    public void Disable()
    {
        Status = DeviceStatus.Disabled;
        PairingCodeHash = null;
        PairingCodeExpiresAtUtc = null;
    }
}
