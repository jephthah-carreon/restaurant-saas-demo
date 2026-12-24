using System.Globalization;
using Demo.Data;
using Demo.Data.Access;
using Demo.Data.Connections;
using Demo.Data.Menus;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Devices;
using Demo.Platform.Identity;
using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Demo.Seed;

/// <summary>
/// Adds the demo's tenants, stores, roles, personas and test accounts that are missing. The only row it changes is a
/// persona membership seeded before persona keys, which gets its key; so it is safe on every start and keeps manual edits.
/// </summary>
public sealed partial class DemoSeeder(IServiceScopeFactory scopes, IOptions<SeedOptions> options, ILogger<DemoSeeder> logger)
{
    private const string AuditName = "demo seed";

    private readonly SeedOptions _options = options.Value;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.BaseDomain))
        {
            throw new InvalidOperationException("Set Seed:BaseDomain to the base domain the tenant hosts use.");
        }

        foreach (var tenant in DemoSeedData.Tenants)
        {
            if (await AddTenantAsync(tenant, cancellationToken) is { } tenantId)
            {
                await AddTenantRowsAsync(tenantId, tenant, cancellationToken);
            }
        }

        await AddPlatformAdminAsync(cancellationToken);
    }

    private async Task<Guid?> AddTenantAsync(SeedTenant seed, CancellationToken cancellationToken)
    {
        await using var scope = PlatformScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenant = await db.Tenants.SingleOrDefaultAsync(row => row.Slug == seed.Slug, cancellationToken);
        if (tenant is null)
        {
            tenant = new Tenant { Slug = seed.Slug, Name = seed.Name, Market = seed.Market, Currency = seed.Currency, TimeZone = seed.Stores[0].TimeZone, IsSeeded = true };
            db.Tenants.Add(tenant);
        }
        else if (!tenant.IsSeeded)
        {
            LogTenantNotSeeded(seed.Slug);
            return null;
        }

        if (!await db.TenantPlacements.AnyAsync(row => row.TenantId == tenant.Id, cancellationToken))
        {
            db.TenantPlacements.Add(new TenantPlacement { TenantId = tenant.Id, DatabaseKey = DatabaseKeys.Main, Region = _options.Region });
        }

        if (!await db.TenantHosts.AnyAsync(row => row.TenantId == tenant.Id, cancellationToken))
        {
            db.TenantHosts.Add(new TenantHost { TenantId = tenant.Id, Host = $"{seed.Slug}.{_options.BaseDomain}", IsPrimary = true });
        }

        await db.SaveChangesAsync(cancellationToken);
        return tenant.Id;
    }

    private async Task AddTenantRowsAsync(Guid tenantId, SeedTenant seed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System(AuditName));
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();

        var storeSlugs = await db.Stores.IncludeArchived().Select(store => store.Slug).ToListAsync(cancellationToken);
        db.Stores.AddRange(seed.Stores
            .Where(store => !storeSlugs.Contains(store.Slug))
            .Select(store => new Store { Slug = store.Slug, Name = store.Name, TimeZone = store.TimeZone, TaxMarket = seed.Market }));
        await db.SaveChangesAsync(cancellationToken);
        await AddHoursAsync(db, seed, cancellationToken);
        await AddTablesAsync(db, seed, cancellationToken);
        await AddTaxesAsync(db, seed, cancellationToken);
        await AddPaymentSettingsAsync(db, seed, cancellationToken);
        await AddOrderingSettingsAsync(db, cancellationToken);
        await AddDevicesAsync(db, cancellationToken);
        await db.ProvisionRolesAsync(cancellationToken);
        await db.ProvisionMenuAsync(cancellationToken);
        await AddMenuAsync(db, seed.Menu, cancellationToken);
        await AddPromoCodeAsync(db, seed, cancellationToken);

        foreach (var persona in seed.Personas)
        {
            await AddMemberAsync(db, users, seed.PersonaEmail(persona), persona.DisplayName, persona.Role, password: null, cancellationToken, persona.Key, persona.StoreSlug);
        }

        if (seed.HasUsOwnerTestAccount)
        {
            if (string.IsNullOrEmpty(_options.UsOwnerPassword))
            {
                LogSkipped(DemoSeedData.UsOwnerEmail, nameof(SeedOptions.UsOwnerPassword));
            }
            else
            {
                await AddMemberAsync(db, users, DemoSeedData.UsOwnerEmail, DemoSeedData.UsOwnerName, SeedRole.System(SystemRoles.Owner),
                    _options.UsOwnerPassword, cancellationToken);
            }
        }
    }

    /// <summary>The weekly hours of each store that has none.</summary>
    private static async Task AddHoursAsync(DemoDbContext db, SeedTenant seed, CancellationToken cancellationToken)
    {
        var bare = await db.Stores
            .Where(store => !db.StoreOpeningPeriods.Any(period => period.StoreId == store.Id))
            .Select(store => new { store.Id, store.Slug })
            .ToListAsync(cancellationToken);
        foreach (var store in bare)
        {
            db.StoreOpeningPeriods.AddRange(
                from hours in seed.Stores.FirstOrDefault(row => row.Slug == store.Slug)?.Hours ?? []
                from day in hours.Days
                select new StoreOpeningPeriod { StoreId = store.Id, Day = day, OpensAt = hours.OpensAt, ClosesAt = hours.ClosesAt });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>A few tables for each store that has never had any: the tour scans one's code.</summary>
    private static async Task AddTablesAsync(DemoDbContext db, SeedTenant seed, CancellationToken cancellationToken)
    {
        var slugs = seed.Stores.Select(store => store.Slug).ToList();
        var bare = await db.Stores
            .Where(store => slugs.Contains(store.Slug) && !db.StoreTables.IncludeArchived().Any(table => table.StoreId == store.Id))
            .Select(store => store.Id)
            .ToListAsync(cancellationToken);
        db.StoreTables.AddRange(
            from storeId in bare
            from number in Enumerable.Range(1, DemoSeedData.TablesPerStore)
            select new StoreTable { StoreId = storeId, Name = number.ToString(CultureInfo.InvariantCulture) });
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The taxes of each store that has never had any: a rerun mustn't undo a visitor's edits.</summary>
    private static async Task AddTaxesAsync(DemoDbContext db, SeedTenant seed, CancellationToken cancellationToken)
    {
        var bare = await db.Stores
            .Where(store => !db.TaxProfiles.Any(profile => profile.StoreId == store.Id))
            .Select(store => new { store.Id, store.Slug })
            .ToListAsync(cancellationToken);
        foreach (var store in bare)
        {
            if (seed.Stores.FirstOrDefault(row => row.Slug == store.Slug) is { } row)
            {
                var profile = row.Taxes.ProfileFor(store.Id);
                profile.TaxId = row.TaxId;
                db.TaxProfiles.Add(profile);
                db.TaxComponents.AddRange(row.Taxes.ComponentsFor(store.Id));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Demo stores take every kind of order, so each can be tried.</summary>
    private static async Task AddOrderingSettingsAsync(DemoDbContext db, CancellationToken cancellationToken)
    {
        var bare = await db.Stores
            .Where(store => !db.StoreOrderingSettings.Any(settings => settings.StoreId == store.Id))
            .Select(store => store.Id)
            .ToListAsync(cancellationToken);
        foreach (var storeId in bare)
        {
            var settings = StoreOrderingSettings.Default(storeId);
            settings.WebDelivery = true;
            settings.WebTable = true;
            db.StoreOrderingSettings.Add(settings);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The payment settings of each store that has none: tips are on where guests expect to leave one (D1.7c).</summary>
    private static async Task AddPaymentSettingsAsync(DemoDbContext db, SeedTenant seed, CancellationToken cancellationToken)
    {
        var bare = await db.Stores
            .Where(store => !db.StorePaymentSettings.Any(settings => settings.StoreId == store.Id))
            .Select(store => store.Id)
            .ToListAsync(cancellationToken);
        foreach (var storeId in bare)
        {
            var settings = StorePaymentSettings.Default(storeId);
            settings.TipsEnabled = seed.Market == Market.US;
            settings.DeliveryFeeMinor = seed.Market == Market.US ? 499 : 700;
            db.StorePaymentSettings.Add(settings);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>An active POS terminal and kiosk in each store that has no devices yet, for seeded orders to come from (D1.12d).</summary>
    private static async Task AddDevicesAsync(DemoDbContext db, CancellationToken cancellationToken)
    {
        var bare = await db.Stores
            .Where(store => !db.Devices.Any(device => device.StoreId == store.Id))
            .Select(store => store.Id)
            .ToListAsync(cancellationToken);
        foreach (var storeId in bare)
        {
            db.Devices.AddRange(
                new Device { StoreId = storeId, Type = DeviceType.Pos, Name = "Front counter", Status = DeviceStatus.Active },
                new Device { StoreId = storeId, Type = DeviceType.Kiosk, Name = "Lobby kiosk", Status = DeviceStatus.Active });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The restaurant's menu, unless it has ever had a category or an item: a rerun mustn't undo a visitor's edits.</summary>
    private static async Task AddMenuAsync(DemoDbContext db, SeedMenu seed, CancellationToken cancellationToken)
    {
        if (await db.Categories.IncludeArchived().AnyAsync(cancellationToken) || await db.MenuItems.IncludeArchived().AnyAsync(cancellationToken))
        {
            return;
        }

        var menuId = await db.Menus.Where(menu => menu.Name == Menu.MainName).Select(menu => menu.Id).SingleAsync(cancellationToken);
        var taxCategories = await db.TaxCategories.ToDictionaryAsync(category => category.Kind, category => category.Id, cancellationToken);
        var groups = new Dictionary<SeedModifierGroup, Guid>(ReferenceEqualityComparer.Instance);
        var items = new Dictionary<SeedMenuItem, Guid>(ReferenceEqualityComparer.Instance);
        foreach (var (category, categoryOrder) in seed.Categories.Select((category, order) => (category, order)))
        {
            var row = new Category { MenuId = menuId, Name = category.Name, SortOrder = categoryOrder };
            db.Categories.Add(row);
            foreach (var (item, itemOrder) in category.Items.Select((item, order) => (item, order)))
            {
                if (!items.TryGetValue(item, out var itemId))
                {
                    itemId = AddItem(db, item, taxCategories[item.TaxCategory], groups);
                    items.Add(item, itemId);
                }

                db.CategoryItems.Add(new CategoryItem { CategoryId = row.Id, MenuItemId = itemId, SortOrder = itemOrder });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The restaurant's promo code, unless it has ever had one.</summary>
    private static async Task AddPromoCodeAsync(DemoDbContext db, SeedTenant seed, CancellationToken cancellationToken)
    {
        if (await db.PromoCodes.IncludeArchived().AnyAsync(cancellationToken))
        {
            return;
        }

        db.PromoCodes.Add(new()
        {
            Code = seed.PromoCode.Code,
            Percent = seed.PromoCode.Percent,
            AmountMinor = seed.PromoCode.AmountMinor,
            MinimumMinor = seed.PromoCode.MinimumMinor,
            Currency = seed.Currency,
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static Guid AddItem(DemoDbContext db, SeedMenuItem seed, Guid taxCategoryId, Dictionary<SeedModifierGroup, Guid> groups)
    {
        var item = new MenuItem
        {
            Name = seed.Name,
            Description = seed.Description,
            BasePrice = seed.Price,
            PresetImageKey = seed.ImageKey,
            TaxCategoryId = taxCategoryId,
            DietaryTags = [.. seed.Tags ?? []],
        };
        db.MenuItems.Add(item);
        foreach (var (group, order) in (seed.Modifiers ?? []).Select((group, order) => (group, order)))
        {
            if (!groups.TryGetValue(group, out var groupId))
            {
                groupId = AddGroup(db, group);
                groups.Add(group, groupId);
            }

            db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = item.Id, ModifierGroupId = groupId, SortOrder = order });
        }

        return item.Id;
    }

    private static Guid AddGroup(DemoDbContext db, SeedModifierGroup seed)
    {
        var group = new ModifierGroup { Name = seed.Name, MinSelections = seed.Min, MaxSelections = seed.Max };
        db.ModifierGroups.Add(group);
        db.ModifierOptions.AddRange(seed.Options.Select((option, order) => new ModifierOption
        {
            ModifierGroupId = group.Id,
            Name = option.Name,
            PriceDelta = option.Price,
            IsDefault = option.IsDefault,
            SortOrder = order,
        }));
        return group.Id;
    }

    private async Task AddMemberAsync(
        DemoDbContext db, UserManager<User> users, string email, string displayName, SeedRole role, string? password,
        CancellationToken cancellationToken, string? personaKey = null, string? storeSlug = null)
    {
        var persona = password is null;
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new User { UserName = email, Email = email, EmailConfirmed = true, IsDemoPersona = persona };
            Check(persona ? await users.CreateAsync(user) : await users.CreateAsync(user, password!), email);
        }
        else if (user.IsDemoPersona != persona)
        {
            LogAccountKindDiffers(email);
            return;
        }

        var existing = await db.Memberships.IncludeArchived().FirstOrDefaultAsync(member => member.UserId == user.Id, cancellationToken);
        if (existing is not null)
        {
            await KeepPersonaKeyAsync(db, existing, personaKey, cancellationToken);
            return;
        }

        var roles = role.SystemKey is { } key
            ? db.Roles.Where(row => row.SystemKey == key)
            : db.Roles.Where(row => row.SystemKey == null && row.Name == role.Name).OrderBy(row => row.Id);
        if (await roles.Select(row => (Guid?)row.Id).FirstOrDefaultAsync(cancellationToken) is not { } roleId)
        {
            LogRoleMissing(email, role.Name);
            return;
        }

        Guid? storeId = null;
        if (storeSlug is not null)
        {
            storeId = await db.Stores.Where(store => store.Slug == storeSlug).Select(store => (Guid?)store.Id).SingleOrDefaultAsync(cancellationToken);
            if (storeId is null)
            {
                LogStoreMissing(email, storeSlug);
                return;
            }
        }

        var membership = new Membership { UserId = user.Id, RoleId = roleId, DisplayName = displayName, AllStores = storeSlug is null, DemoPersonaKey = personaKey };
        db.Memberships.Add(membership);
        if (storeId is { } only)
        {
            db.MembershipStores.Add(new MembershipStore { MembershipId = membership.Id, StoreId = only });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    // Memberships seeded before persona keys existed get their key; a key set by hand is left alone.
    private static async Task KeepPersonaKeyAsync(DemoDbContext db, Membership member, string? personaKey, CancellationToken cancellationToken)
    {
        if (personaKey is null || member.DemoPersonaKey is not null
            || await db.Memberships.IncludeArchived().AnyAsync(other => other.DemoPersonaKey == personaKey, cancellationToken))
        {
            return;
        }

        member.DemoPersonaKey = personaKey;
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task AddPlatformAdminAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_options.PlatformAdminPassword))
        {
            LogSkipped(DemoSeedData.PlatformAdminEmail, nameof(SeedOptions.PlatformAdminPassword));
            return;
        }

        await using var scope = PlatformScope();
        var staff = scope.ServiceProvider.GetRequiredService<UserManager<PlatformUser>>();
        if (await staff.FindByEmailAsync(DemoSeedData.PlatformAdminEmail) is not null)
        {
            return;
        }

        var admin = new PlatformUser
        {
            UserName = DemoSeedData.PlatformAdminEmail,
            Email = DemoSeedData.PlatformAdminEmail,
            EmailConfirmed = true,
            DisplayName = DemoSeedData.PlatformAdminName,
        };
        Check(await staff.CreateAsync(admin, _options.PlatformAdminPassword), DemoSeedData.PlatformAdminEmail);
    }

    private AsyncServiceScope PlatformScope()
    {
        var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System(AuditName));
        scope.ServiceProvider.GetRequiredService<DatabaseLoginContext>().UsePlatform();
        return scope;
    }

    private static void Check(IdentityResult result, string email)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Couldn't seed {email}: {string.Join(" ", result.Errors.Select(error => error.Description))}");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped {Email}: set Seed:{Setting} to seed it.")]
    private partial void LogSkipped(string email, string setting);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped tenant {Slug}: a tenant with that slug exists and is not one of the demo's own.")]
    private partial void LogTenantNotSeeded(string slug);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped {Email}: an account with that email exists and is the other kind (demo persona or test account).")]
    private partial void LogAccountKindDiffers(string email);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped the membership of {Email}: the tenant has no open store {Store}.")]
    private partial void LogStoreMissing(string email, string store);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped the membership of {Email}: the tenant has no role {Role}.")]
    private partial void LogRoleMissing(string email, string role);
}
