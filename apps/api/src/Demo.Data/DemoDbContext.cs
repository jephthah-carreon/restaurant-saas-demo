using Demo.Data.Conventions;
using Demo.Platform.Access;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data;

/// <summary>
/// The application's tables, including ASP.NET Core Identity's user store in the <c>identity</c> schema. Connections come
/// from <see cref="Connections.IDbConnectionFactory"/>.
/// </summary>
public sealed class DemoDbContext(DbContextOptions<DemoDbContext> options, ITenantContext tenant)
    : IdentityUserContext<User, Guid>(options)
{
    private const int EnumLength = 32;

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<TenantPlacement> TenantPlacements => Set<TenantPlacement>();

    public DbSet<TenantHost> TenantHosts => Set<TenantHost>();

    public DbSet<Store> Stores => Set<Store>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<MembershipStore> MembershipStores => Set<MembershipStore>();

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<TenantSettings> TenantSettings => Set<TenantSettings>();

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

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        if (builder.Model.FindEntityType(typeof(IdentityUserPasskey<Guid>)) is null)
        {
            throw new InvalidOperationException(
                "Identity built its tables without passkeys: register the context with AddDemoData, which sets the store schema version.");
        }

        builder.Entity<IdentityUserClaim<Guid>>().ToTable("UserClaim", Schemas.Identity);
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("UserLogin", Schemas.Identity);
        builder.Entity<IdentityUserToken<Guid>>().ToTable("UserToken", Schemas.Identity);
        builder.Entity<IdentityUserPasskey<Guid>>().ToTable("UserPasskey", Schemas.Identity);

        builder.ApplyConfigurationsFromAssembly(typeof(DemoDbContext).Assembly);
        StandardColumns.Apply(builder);
        TenantOwnership.Apply(builder, () => CurrentTenantId);
    }
}
