using Demo.Platform.Data;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;

namespace Demo.Platform.Ordering;

/// <summary>Who delivers (D25.3).</summary>
public enum DeliveryProvider
{
    /// <summary>The store itself.</summary>
    Manual,

    /// <summary>Reserved; nothing makes these.</summary>
    DoorDashDrive,

    /// <summary>Reserved; nothing makes these.</summary>
    UberDirect,
}

/// <summary>Where a delivery is.</summary>
public enum DeliveryStatus
{
    Pending,
    OutForDelivery,
    Delivered,
    Cancelled,
}

/// <summary>One attempt to bring an order to its customer. Fees are in minor units of the order's currency.</summary>
public sealed class DeliveryJob : IHasStandardColumns, ITenantOwned
{
    public const int MaxExternalIdLength = 200;

    public const int MaxTrackingUrlLength = 500;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid OrderId { get; init; }

    public DeliveryProvider Provider { get; init; } = DeliveryProvider.Manual;

    /// <summary>The delivery's id at the provider.</summary>
    public string? ExternalId { get; set; }

    public DeliveryStatus Status { get; set; } = DeliveryStatus.Pending;

    public long? QuotedFeeMinor { get; set; }

    public long? ActualFeeMinor { get; set; }

    /// <summary>The courier's page, which can show where the customer lives.</summary>
    [PersonalData]
    public string? TrackingUrl { get; set; }

    [PersonalData]
    public string? CourierName { get; set; }

    [PersonalData]
    public string? CourierPhone { get; set; }

    public DateTime? OutAtUtc { get; set; }

    public DateTime? DeliveredAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
