using Demo.Data;
using Demo.Data.Access;
using Demo.Data.Connections;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Devices;
using Demo.Platform.Identity;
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
        await AddDevicesAsync(db, cancellationToken);
        await db.ProvisionRolesAsync(cancellationToken);

        foreach (var persona in seed.Personas)
        {
            await AddMemberAsync(db, users, seed.PersonaEmail(persona), persona.DisplayName, persona.Role, password: null, cancellationToken, persona.Key);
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

    private async Task AddMemberAsync(
        DemoDbContext db, UserManager<User> users, string email, string displayName, SeedRole role, string? password,
        CancellationToken cancellationToken, string? personaKey = null)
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

        db.Memberships.Add(new Membership { UserId = user.Id, RoleId = roleId, DisplayName = displayName, AllStores = true, DemoPersonaKey = personaKey });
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped the membership of {Email}: the tenant has no role {Role}.")]
    private partial void LogRoleMissing(string email, string role);
}
