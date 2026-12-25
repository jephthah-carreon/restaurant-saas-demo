using System.Globalization;
using Demo.Data;
using Demo.Data.Access;
using Demo.Data.Menus;
using Demo.Platform.Access;
using Demo.Platform.Devices;
using Demo.Platform.Identity;
using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Demo.Features.DemoRestaurants;

/// <summary>
/// Gives the scope's tenant what a demo restaurant starts with: stores that take orders, a menu, taxes, roles and
/// personas. It adds only what is missing, so running it again keeps every edit.
/// </summary>
public sealed partial class DemoRestaurantSetup(DemoDbContext db, UserManager<User> users, ILogger<DemoRestaurantSetup> logger)
{
    private const int TablesPerStore = 4;

    private const string CombosCategory = "Meals";

    public async Task AddAsync(SeedTenant seed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(seed);
        var storeSlugs = await db.Stores.IncludeArchived().Select(store => store.Slug).ToListAsync(cancellationToken);
        db.Stores.AddRange(seed.Stores
            .Where(store => !storeSlugs.Contains(store.Slug))
            .Select(store => new Store { Slug = store.Slug, Name = store.Name, TimeZone = store.TimeZone, TaxMarket = seed.Market }));
        await db.SaveChangesAsync(cancellationToken);
        await AddHoursAsync(seed, cancellationToken);
        await AddTablesAsync(seed, cancellationToken);
        await AddTaxesAsync(seed, cancellationToken);
        await AddPaymentSettingsAsync(seed, cancellationToken);
        await AddOrderingSettingsAsync(cancellationToken);
        await AddDevicesAsync(cancellationToken);
        await db.ProvisionRolesAsync(cancellationToken);
        await db.AddRolesAsync(seed.Roles, cancellationToken);
        await db.ProvisionMenuAsync(cancellationToken);
        await AddMenuAsync(seed.Menu, cancellationToken);
        await AddComboAsync(seed.Menu.Combo, cancellationToken);
        await AddPromoCodeAsync(seed, cancellationToken);
        foreach (var persona in seed.Personas)
        {
            await AddMemberAsync(seed.PersonaEmail(persona), persona.DisplayName, persona.Role, password: null, cancellationToken, persona.Key, persona.StoreSlug);
        }
    }

    /// <summary>Adds the member, and the account when no one has the email: a persona without a password.</summary>
    /// <param name="email">The account's email.</param>
    /// <param name="displayName">The name it has in this restaurant.</param>
    /// <param name="role">The role it holds.</param>
    /// <param name="password">The account's password; <see langword="null"/> makes it a demo persona.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <param name="personaKey">The persona's fixed key.</param>
    /// <param name="storeSlug">The one store it works in; <see langword="null"/> for every store.</param>
    public async Task AddMemberAsync(
        string email, string displayName, SeedRole role, string? password,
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
            await KeepPersonaKeyAsync(existing, personaKey, cancellationToken);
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
    private async Task KeepPersonaKeyAsync(Membership member, string? personaKey, CancellationToken cancellationToken)
    {
        if (personaKey is null || member.DemoPersonaKey is not null
            || await db.Memberships.IncludeArchived().AnyAsync(other => other.DemoPersonaKey == personaKey, cancellationToken))
        {
            return;
        }

        member.DemoPersonaKey = personaKey;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The weekly hours of each store that has none.</summary>
    private async Task AddHoursAsync(SeedTenant seed, CancellationToken cancellationToken)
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
    private async Task AddTablesAsync(SeedTenant seed, CancellationToken cancellationToken)
    {
        var slugs = seed.Stores.Select(store => store.Slug).ToList();
        var bare = await db.Stores
            .Where(store => slugs.Contains(store.Slug) && !db.StoreTables.IncludeArchived().Any(table => table.StoreId == store.Id))
            .Select(store => store.Id)
            .ToListAsync(cancellationToken);
        db.StoreTables.AddRange(
            from storeId in bare
            from number in Enumerable.Range(1, TablesPerStore)
            select new StoreTable { StoreId = storeId, Name = number.ToString(CultureInfo.InvariantCulture) });
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The taxes of each store that has never had any: a rerun mustn't undo a visitor's edits.</summary>
    private async Task AddTaxesAsync(SeedTenant seed, CancellationToken cancellationToken)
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
    private async Task AddOrderingSettingsAsync(CancellationToken cancellationToken)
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
    private async Task AddPaymentSettingsAsync(SeedTenant seed, CancellationToken cancellationToken)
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
    private async Task AddDevicesAsync(CancellationToken cancellationToken)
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
    private async Task AddMenuAsync(SeedMenu seed, CancellationToken cancellationToken)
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
                    itemId = AddItem(item, taxCategories[item.TaxCategory], groups);
                    items.Add(item, itemId);
                }

                db.CategoryItems.Add(new CategoryItem { CategoryId = row.Id, MenuItemId = itemId, SortOrder = itemOrder });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// The menu's combo, unless the restaurant has ever had one, in a category of its own at the end. It is made of the dishes
    /// the restaurant still has by that name, since a visitor may have changed the menu; without one to choose from in each
    /// group it isn't added.
    /// </summary>
    private async Task AddComboAsync(SeedCombo seed, CancellationToken cancellationToken)
    {
        // Someone may be changing the menu now.
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var menu = await db.Menus.Where(row => row.Name == Menu.MainName).Select(row => new { row.Id, row.TenantId }).SingleAsync(cancellationToken);
        await db.LockUntilCommitAsync(TenantMenus.LockName(menu.TenantId), cancellationToken);
        if (await db.MenuItems.IncludeArchived().AnyAsync(item => item.Kind == MenuItemKind.Combo, cancellationToken))
        {
            return;
        }

        var names = seed.Groups.SelectMany(group => group.Parts).Select(part => part.Item.Name).ToList();
        var dishes = (await db.MenuItems.AsTracking().Where(item => names.Contains(item.Name)).ToListAsync(cancellationToken)).ToLookup(item => item.Name);
        var groups = seed.Groups.Select(group => (group.Name, Parts: group.Parts.Where(part => dishes.Contains(part.Item.Name)).ToList())).ToList();
        if (groups.Exists(group => group.Parts.Count == 0))
        {
            return;
        }

        var category = new Category
        {
            MenuId = menu.Id,
            Name = CombosCategory,
            SortOrder = await db.Categories.MaxAsync(row => (int?)row.SortOrder, cancellationToken) + 1 ?? 0,
        };
        db.Categories.Add(category);
        var combo = new MenuItem
        {
            Kind = MenuItemKind.Combo,
            Name = seed.Name,
            Description = seed.Description,
            BasePrice = seed.Price,
            PresetImageKey = seed.ImageKey,
            TaxCategoryId = await db.TaxCategories.Where(row => row.Kind == TaxCategoryKind.PreparedFood).Select(row => row.Id).SingleAsync(cancellationToken),
        };
        db.MenuItems.Add(combo);
        db.CategoryItems.Add(new CategoryItem { CategoryId = category.Id, MenuItemId = combo.Id, SortOrder = 0 });
        foreach (var (group, order) in groups.Select((group, order) => (group, order)))
        {
            var row = new ModifierGroup { Name = group.Name, MinSelections = 1, MaxSelections = 1 };
            db.ModifierGroups.Add(row);
            db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = combo.Id, ModifierGroupId = row.Id, SortOrder = order });
            db.ModifierOptions.AddRange(group.Parts.Select((part, place) => new ModifierOption
            {
                ModifierGroupId = row.Id,
                Name = part.Item.Name,
                PriceDelta = part.Price,
                IsDefault = place == 0,
                LinkedMenuItemId = dishes[part.Item.Name].First().Id,
                SortOrder = place,
            }));
        }

        // Whoever buys one of its mains alone is asked about the meal.
        foreach (var part in groups[0].Parts)
        {
            dishes[part.Item.Name].First().MealUpgradeComboId = combo.Id;
        }

        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
    }

    /// <summary>The restaurant's promo code, unless it has ever had one.</summary>
    private async Task AddPromoCodeAsync(SeedTenant seed, CancellationToken cancellationToken)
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

    private Guid AddItem(SeedMenuItem seed, Guid taxCategoryId, Dictionary<SeedModifierGroup, Guid> groups)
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
                groupId = AddGroup(group);
                groups.Add(group, groupId);
            }

            db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = item.Id, ModifierGroupId = groupId, SortOrder = order });
        }

        return item.Id;
    }

    private Guid AddGroup(SeedModifierGroup seed)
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

    private static void Check(IdentityResult result, string email)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Couldn't seed {email}: {string.Join(" ", result.Errors.Select(error => error.Description))}");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped {Email}: an account with that email exists and is the other kind (demo persona or test account).")]
    private partial void LogAccountKindDiffers(string email);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped the membership of {Email}: the tenant has no open store {Store}.")]
    private partial void LogStoreMissing(string email, string store);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped the membership of {Email}: the tenant has no role {Role}.")]
    private partial void LogRoleMissing(string email, string role);
}
