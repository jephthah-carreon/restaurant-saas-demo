using Demo.Data.Conventions;
using Demo.Data.Interceptors;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Devices;
using Demo.Platform.Email;
using Demo.Platform.Idempotency;
using Demo.Platform.Identity;
using Demo.Platform.Jobs;
using Demo.Platform.Menus;
using Demo.Platform.Messaging;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Reporting;
using Demo.Platform.Support;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Demo.Data;

/// <summary>
/// The application's tables, including ASP.NET Core Identity's user store in the <c>identity</c> schema. Connections come
/// from <see cref="Connections.IDbConnectionFactory"/>.
/// </summary>
public sealed class DemoDbContext(
    DbContextOptions<DemoDbContext> options, ITenantContext tenant, IStoreScopeContext? storeScope = null)
    : IdentityUserContext<User, Guid>(options)
{
    private const int EnumLength = 32;

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<TenantPlacement> TenantPlacements => Set<TenantPlacement>();

    public DbSet<Plan> Plans => Set<Plan>();

    public DbSet<TenantHost> TenantHosts => Set<TenantHost>();

    public DbSet<DemoSlot> DemoSlots => Set<DemoSlot>();

    public DbSet<Store> Stores => Set<Store>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<MembershipStore> MembershipStores => Set<MembershipStore>();

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<TenantSettings> TenantSettings => Set<TenantSettings>();

    public DbSet<Invite> Invites => Set<Invite>();

    public DbSet<PasswordReset> PasswordResets => Set<PasswordReset>();

    public DbSet<SupportSession> SupportSessions => Set<SupportSession>();

    public DbSet<TenantNotice> TenantNotices => Set<TenantNotice>();

    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<IdempotencyKey> IdempotencyKeys => Set<IdempotencyKey>();

    public DbSet<ProcessedWebhook> ProcessedWebhooks => Set<ProcessedWebhook>();

    public DbSet<OutgoingEmail> OutgoingEmails => Set<OutgoingEmail>();

    public DbSet<JobRun> JobRuns => Set<JobRun>();

    public DbSet<Device> Devices => Set<Device>();

    public DbSet<PaymentAccount> PaymentAccounts => Set<PaymentAccount>();

    public DbSet<StorePaymentSettings> StorePaymentSettings => Set<StorePaymentSettings>();

    public DbSet<StoreOrderingSettings> StoreOrderingSettings => Set<StoreOrderingSettings>();

    public DbSet<TaxCategory> TaxCategories => Set<TaxCategory>();

    public DbSet<TaxProfile> TaxProfiles => Set<TaxProfile>();

    public DbSet<TaxComponent> TaxComponents => Set<TaxComponent>();

    public DbSet<Menu> Menus => Set<Menu>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<CategoryItem> CategoryItems => Set<CategoryItem>();

    public DbSet<MenuItem> MenuItems => Set<MenuItem>();

    public DbSet<ModifierGroup> ModifierGroups => Set<ModifierGroup>();

    public DbSet<MenuItemModifierGroup> MenuItemModifierGroups => Set<MenuItemModifierGroup>();

    public DbSet<ModifierOption> ModifierOptions => Set<ModifierOption>();

    public DbSet<MenuImage> MenuImages => Set<MenuImage>();

    public DbSet<PromoCode> PromoCodes => Set<PromoCode>();

    public DbSet<StoreTable> StoreTables => Set<StoreTable>();

    public DbSet<StoreOpeningPeriod> StoreOpeningPeriods => Set<StoreOpeningPeriod>();

    public DbSet<StoreMenuItem> StoreMenuItems => Set<StoreMenuItem>();

    public DbSet<StoreModifierOption> StoreModifierOptions => Set<StoreModifierOption>();

    public DbSet<StoreSoldOut> StoreSoldOuts => Set<StoreSoldOut>();

    /// <summary>Orders. Their lines, taxes, payments and the rest have no set of their own: the store scope filter is on the order.</summary>
    public DbSet<Order> Orders => Set<Order>();

    public DbSet<Customer> Customers => Set<Customer>();

    /// <summary>Paid orders and refunds as the reports count them, straight from the orders.</summary>
    public DbSet<SalesEntry> SalesEntries => Set<SalesEntry>();

    public DbSet<ProductEntry> ProductEntries => Set<ProductEntry>();

    public DbSet<TaxEntry> TaxEntries => Set<TaxEntry>();

    public DbSet<RefundEntry> RefundEntries => Set<RefundEntry>();

    public DbSet<DiscountEntry> DiscountEntries => Set<DiscountEntry>();

    public DbSet<SalesDay> SalesDays => Set<SalesDay>();

    public DbSet<SalesHour> SalesHours => Set<SalesHour>();

    public DbSet<ProductDay> ProductDays => Set<ProductDay>();

    public DbSet<TaxDay> TaxDays => Set<TaxDay>();

    public DbSet<SummaryProgress> SummaryProgress => Set<SummaryProgress>();

    /// <summary>The scope's tenant, or <see langword="null"/> when none is set.</summary>
    internal Guid? ScopeTenantId => tenant.TenantId;

    /// <summary>The tenant the <see cref="QueryFilters.Tenant"/> filter compares with, read when each query runs.</summary>
    internal Guid CurrentTenantId => tenant.TenantId ?? throw new InvalidOperationException(
        "No tenant is set for this scope; platform code must call IgnoreTenantFilter().");

    /// <summary>The scope's store scope; every store when none was set.</summary>
    internal StoreScope StoreScope => storeScope?.Current ?? StoreScope.All;

    /// <summary>Whether the <see cref="QueryFilters.StoreScope"/> filter lets every store through, read when each query runs.</summary>
    internal bool AllStoresInScope => StoreScope.AllStores;

    /// <summary>The stores the <see cref="QueryFilters.StoreScope"/> filter lets through when the scope lists stores.</summary>
    internal IReadOnlyCollection<Guid> StoresInScope => StoreScope.StoreIds;

    /// <summary>The transaction <see cref="AuditChainInterceptor"/> opened around the save under way.</summary>
    internal IDbContextTransaction? AuditTransaction { get; set; }

    /// <remarks>
    /// EF doesn't call an interceptor's <c>SaveChangesFailed</c> for a save that lost a concurrency race, so what they hold
    /// for that save is let go here: the audit entries it added, and the transaction that locks the audit chain.
    /// </remarks>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        try
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
        catch (DbUpdateConcurrencyException)
        {
            AuditInterceptor.Forget(this);
            AuditChainInterceptor.EndOwned(this, commit: false);
            throw;
        }
    }

    /// <inheritdoc cref="SaveChanges(bool)" path="/remarks"/>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            AuditInterceptor.Forget(this);
            await AuditChainInterceptor.EndOwnedAsync(this, commit: false);
            throw;
        }
    }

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
        StoreOwnership.Apply(builder, () => AllStoresInScope, () => StoresInScope);
    }
}
