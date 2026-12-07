using Demo.Data.Conventions;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data;

/// <summary>The application's tables. Connections come from <see cref="Connections.IDbConnectionFactory"/>.</summary>
public sealed class DemoDbContext(DbContextOptions<DemoDbContext> options, ITenantContext tenant) : DbContext(options)
{
    private const int EnumLength = 32;

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<TenantPlacement> TenantPlacements => Set<TenantPlacement>();

    public DbSet<Store> Stores => Set<Store>();

    /// <summary>The scope's tenant, or <see langword="null"/> when none is set.</summary>
    internal Guid? ScopeTenantId => tenant.TenantId;

    /// <summary>The tenant the <see cref="QueryFilters.Tenant"/> filter compares with, read when each query runs.</summary>
    internal Guid CurrentTenantId => tenant.TenantId ?? throw new InvalidOperationException(
        "No tenant is set for this scope; platform code must call IgnoreTenantFilter().");

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveColumnType("datetime2").HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveColumnType("datetime2").HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(EnumLength).AreUnicode(false);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(DemoDbContext).Assembly);
        StandardColumns.Apply(modelBuilder);
        TenantOwnership.Apply(modelBuilder, () => CurrentTenantId);
    }
}
