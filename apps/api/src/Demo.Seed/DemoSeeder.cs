using Demo.Data;
using Demo.Data.Access;
using Demo.Data.Connections;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Demo.Seed;

/// <summary>
/// Adds the demo's tenants, stores, roles, personas and test accounts that are missing. It never changes a row that
/// exists, so it is safe on every start and keeps manual edits.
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
            var tenantId = await AddTenantAsync(tenant, cancellationToken);
            await AddTenantRowsAsync(tenantId, tenant, cancellationToken);
        }

        await AddPlatformAdminAsync(cancellationToken);
    }

    private async Task<Guid> AddTenantAsync(SeedTenant seed, CancellationToken cancellationToken)
    {
        await using var scope = PlatformScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenant = await db.Tenants.SingleOrDefaultAsync(row => row.Slug == seed.Slug, cancellationToken);
        if (tenant is null)
        {
            tenant = new Tenant { Slug = seed.Slug, Name = seed.Name, Market = seed.Market, Currency = seed.Currency, IsSeeded = true };
            db.Tenants.Add(tenant);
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
            .Select(store => new Store { Slug = store.Slug, Name = store.Name, TimeZone = store.TimeZone }));
        await db.SaveChangesAsync(cancellationToken);
        await db.ProvisionRolesAsync(cancellationToken);

        foreach (var persona in seed.Personas)
        {
            await AddMemberAsync(db, users, seed.PersonaEmail(persona), persona.DisplayName, persona.RoleName, password: null, cancellationToken);
        }

        if (seed == DemoSeedData.HarborGrill)
        {
            if (string.IsNullOrEmpty(_options.UsOwnerPassword))
            {
                LogSkipped(DemoSeedData.UsOwnerEmail, nameof(SeedOptions.UsOwnerPassword));
            }
            else
            {
                await AddMemberAsync(db, users, DemoSeedData.UsOwnerEmail, DemoSeedData.UsOwnerName, SystemRoles.Owner.Name,
                    _options.UsOwnerPassword, cancellationToken);
            }
        }
    }

    private static async Task AddMemberAsync(
        DemoDbContext db, UserManager<User> users, string email, string displayName, string roleName, string? password,
        CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new User { UserName = email, Email = email, EmailConfirmed = true, IsDemoPersona = password is null };
            Check(password is null ? await users.CreateAsync(user) : await users.CreateAsync(user, password), email);
        }

        if (await db.Memberships.IncludeArchived().AnyAsync(member => member.UserId == user.Id, cancellationToken))
        {
            return;
        }

        var roleId = await db.Roles.Where(role => role.Name == roleName).Select(role => role.Id).SingleAsync(cancellationToken);
        db.Memberships.Add(new Membership { UserId = user.Id, RoleId = roleId, DisplayName = displayName, AllStores = true });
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
}
