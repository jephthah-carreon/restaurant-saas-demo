namespace Demo.Platform.Tenancy;

/// <summary>The tenant the current scope works for.</summary>
public interface ITenantContext
{
    /// <summary>The current tenant, or <see langword="null"/> when none is set, as in platform work and jobs.</summary>
    Guid? TenantId { get; }
}
