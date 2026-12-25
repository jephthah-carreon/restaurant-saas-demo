using Demo.Platform.Data;

namespace Demo.Platform.Tenancy;

/// <summary>A tenant's own settings, one row per tenant; a tenant without a row has every setting at its default.</summary>
public sealed class TenantSettings : IHasStandardColumns, ITenantOwned
{
    public const int MinKeepOrderDetailsDays = 30;
    public const int MaxKeepOrderDetailsDays = 3650;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>Staff without MFA must set it up at their next sign-in before doing anything else.</summary>
    public bool RequireStaffMfa { get; set; }

    /// <summary>
    /// How many days after an order was placed its customer's details are emptied (D9.5 (5)); <see langword="null"/> keeps them.
    /// </summary>
    public int? KeepOrderDetailsDays { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
