using Demo.Platform.Access;
using Demo.Platform.Data;

namespace Demo.Platform.Tenancy;

/// <summary>One stretch of a store's week when it is open, in the store's own time. A day with a break has two.</summary>
public sealed class StoreOpeningPeriod : IHasStandardColumns, ITenantOwned, IStoreOwned
{
    public const int MaxPerDay = 3;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid StoreId { get; init; }

    /// <summary>The day it opens.</summary>
    public required DayOfWeek Day { get; init; }

    public required TimeOnly OpensAt { get; init; }

    /// <summary>When it closes: the next day when this isn't after <see cref="OpensAt"/>, so equal times are 24 hours.</summary>
    public required TimeOnly ClosesAt { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
