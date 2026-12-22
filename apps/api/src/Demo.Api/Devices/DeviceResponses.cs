using Demo.Api.Concurrency;
using Demo.Platform.Devices;

namespace Demo.Api.Devices;

/// <summary>A POS terminal or kiosk.</summary>
/// <param name="Id">The device's id.</param>
/// <param name="StoreId">The store it belongs to.</param>
/// <param name="StoreName">That store's name.</param>
/// <param name="Type">POS or kiosk.</param>
/// <param name="Name">What staff call it, such as Front counter.</param>
/// <param name="Status">Unpaired (waiting for a pairing code to be used), active or disabled.</param>
/// <param name="PairingCodeExpiresAt">When its current pairing code stops working; null when it has none.</param>
/// <param name="ReaderId">The card reader linked to it, if any.</param>
/// <param name="LastSeenAt">When it last called the API; null when it never has.</param>
/// <param name="AllowCash">POS: whether it takes cash.</param>
/// <param name="IdleResetSeconds">Kiosk: seconds without a touch before it starts over.</param>
/// <param name="Etag">The version to send in If-Match when changing it.</param>
/// <param name="StoreArchived">Its store is archived: it can only be disabled, to free its plan place.</param>
public sealed record DeviceResponse(
    Guid Id,
    Guid StoreId,
    string StoreName,
    DeviceType Type,
    string Name,
    DeviceStatus Status,
    DateTimeOffset? PairingCodeExpiresAt,
    string? ReaderId,
    DateTimeOffset? LastSeenAt,
    bool AllowCash,
    int IdleResetSeconds,
    string Etag,
    bool StoreArchived)
{
    internal static DeviceResponse From(Device device, string storeName, DateTime now, bool storeArchived) => new(
        device.Id,
        device.StoreId,
        storeName,
        device.Type,
        device.Name,
        device.Status,
        device.PairingCodeExpiresAtUtc is { } expires && expires > now ? new DateTimeOffset(expires, TimeSpan.Zero) : null,
        device.ReaderId,
        device.LastSeenAtUtc is { } seen ? new DateTimeOffset(seen, TimeSpan.Zero) : null,
        device.AllowCash,
        device.IdleResetSeconds,
        ETags.For(device.RowVersion),
        storeArchived);
}

/// <summary>How many devices count against the plan.</summary>
/// <param name="InUse">Devices that aren't disabled.</param>
/// <param name="Max">How many the plan allows.</param>
public sealed record DeviceAllowanceResponse(int InUse, int Max);
