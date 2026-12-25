using Demo.Data;
using Demo.Data.Connections;
using Demo.Features.DemoRestaurants;
using Demo.Platform.Access;
using Demo.Platform.Audit;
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
        foreach (var tenant in DemoSeedData.Tenants)
        {
            await AddAsync(tenant, cancellationToken);
        }

        await AddPlatformAdminAsync(cancellationToken);
    }

    /// <summary>Adds what is missing of the tenant. Returns its id, or nothing when its slug belongs to a tenant that isn't the demo's.</summary>
    internal async Task<Guid?> AddAsync(SeedTenant seed, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.BaseDomain))
        {
            throw new InvalidOperationException("Set Seed:BaseDomain to the base domain the tenant hosts use.");
        }

        if (await AddTenantAsync(seed, cancellationToken) is not { } tenantId)
        {
            return null;
        }

        await AddTenantRowsAsync(tenantId, seed, cancellationToken);
        return tenantId;
    }

    private async Task<Guid?> AddTenantAsync(SeedTenant seed, CancellationToken cancellationToken)
    {
        await using var scope = PlatformScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenant = await db.Tenants.SingleOrDefaultAsync(row => row.Slug == seed.Slug, cancellationToken);
        if (tenant is null)
        {
            tenant = new Tenant { Id = seed.Id ?? Guid.Empty, Slug = seed.Slug, Name = seed.Name, Market = seed.Market, Currency = seed.Currency, TimeZone = seed.Stores[0].TimeZone, IsSeeded = true };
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
        var setup = scope.ServiceProvider.GetRequiredService<DemoRestaurantSetup>();

        await setup.AddAsync(seed, cancellationToken);

        if (seed.HasUsOwnerTestAccount)
        {
            if (string.IsNullOrEmpty(_options.UsOwnerPassword))
            {
                LogSkipped(DemoSeedData.UsOwnerEmail, nameof(SeedOptions.UsOwnerPassword));
            }
            else
            {
                await setup.AddMemberAsync(DemoSeedData.UsOwnerEmail, DemoSeedData.UsOwnerName, SeedRole.System(SystemRoles.Owner),
                    _options.UsOwnerPassword, cancellationToken);
            }
        }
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
}
