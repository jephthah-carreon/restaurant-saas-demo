using Demo.Platform.Data;

namespace Demo.Platform.Tenancy;

/// <summary>A restaurant business on the platform, reached at its own host name.</summary>
public sealed class Tenant : IHasStandardColumns
{
    public Guid Id { get; init; }

    /// <summary>The host-name label: <c>{slug}.&lt;domain&gt;</c>.</summary>
    public required string Slug { get; set; }

    public required string Name { get; set; }

    public required Market Market { get; set; }

    /// <summary>The ISO 4217 code every amount for this tenant is in.</summary>
    public required string Currency { get; set; }

    /// <summary>The IANA time zone the tenant's account-level dates are shown in, such as <c>America/New_York</c>.</summary>
    public required string TimeZone { get; set; }

    public TenantStatus Status { get; set; } = TenantStatus.Active;

    /// <summary>The <see cref="Plan"/> whose limits the tenant has.</summary>
    public string PlanKey { get; set; } = PlanKeys.Standard;

    /// <summary>The <see cref="TenantFeatures"/> switched off for the tenant.</summary>
    public List<string> DisabledFeatures { get; set; } = [];

    /// <summary>When the tenant was deleted; its row stays for the record and its slug stays taken, but a visitor's own restaurant goes for good (D21.1 (4)).</summary>
    public DateTime? DeletedAtUtc { get; set; }

    /// <summary>One of the demo's own tenants, which visitors can't suspend, delete or move to another market.</summary>
    public bool IsSeeded { get; set; }

    /// <summary>
    /// The demo admin whose own restaurant this is (D1.2m), <see langword="null"/> for any other tenant: only their browser can
    /// open it. The id outlives the account, which is deleted after 24 hours.
    /// </summary>
    public Guid? VisitorId { get; init; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
