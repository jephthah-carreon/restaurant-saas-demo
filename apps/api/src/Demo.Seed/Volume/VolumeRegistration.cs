using Demo.Data;
using Demo.Data.Connections;
using Demo.Platform.Audit;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Demo.Seed.Volume;

/// <summary>
/// Adds the large restaurant to the catalog of the main database, read-only and with its own database (D6.2). It waits
/// for the first summaries of its orders, so nobody meets it half ready.
/// </summary>
public sealed partial class VolumeRegistration(
    IServiceScopeFactory scopes,
    IDbConnectionFactory connections,
    IOptions<SeedOptions> seed,
    IOptions<VolumeOptions> options,
    TimeProvider time,
    ILogger<VolumeRegistration> logger)
{
    private static readonly TimeSpan _pause = TimeSpan.FromSeconds(5);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(seed.Value.BaseDomain))
        {
            throw new InvalidOperationException("Set Seed:BaseDomain to the base domain the tenant hosts use.");
        }

        await using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var known = await db.Tenants.SingleOrDefaultAsync(tenant => tenant.Slug == BigDataBistro.Slug, cancellationToken);
        if (known is not null)
        {
            if (known.Id != BigDataBistro.TenantId)
            {
                throw new InvalidOperationException($"Another restaurant has the slug {BigDataBistro.Slug}.");
            }

            LogKnown(known.Name);
            return;
        }

        var restaurant = await ReadyAsync(cancellationToken);
        db.Tenants.Add(new Tenant
        {
            Id = restaurant.Id,
            Slug = restaurant.Slug,
            Name = restaurant.Name,
            Market = restaurant.Market,
            Currency = restaurant.Currency,
            TimeZone = restaurant.TimeZone,
            IsSeeded = true,
        });
        db.TenantHosts.Add(new TenantHost { TenantId = restaurant.Id, Host = $"{restaurant.Slug}.{seed.Value.BaseDomain}", IsPrimary = true });
        db.TenantPlacements.Add(new TenantPlacement
        {
            TenantId = restaurant.Id,
            DatabaseKey = DatabaseKeys.Performance,
            Region = seed.Value.Region,
            Tier = PlacementTier.Dedicated,
            State = PlacementState.ReadOnly,
        });
        await db.SaveChangesAsync(cancellationToken);
        LogAdded(restaurant.Name);
    }

    /// <summary>The restaurant in its own database, once its summaries are built.</summary>
    private async Task<Tenant> ReadyAsync(CancellationToken cancellationToken)
    {
        var until = time.GetUtcNow() + options.Value.RegisterWithin;
        while (true)
        {
            await using (var scope = Scope())
            {
                var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
                db.Database.SetConnectionString(connections.ConnectionString(DatabaseKeys.Performance, DatabaseLogin.Platform));
                // The job writes its progress when every day is built.
                if (await db.SummaryProgress.AnyAsync(cancellationToken) && await db.SalesDays.IgnoreTenantFilter().AnyAsync(cancellationToken))
                {
                    return await db.Tenants.SingleAsync(tenant => tenant.Id == BigDataBistro.TenantId, cancellationToken);
                }
            }

            if (time.GetUtcNow() >= until)
            {
                throw new TimeoutException("The summaries of the large restaurant aren't built. Is the worker of its database running?");
            }

            LogWaiting();
            await Task.Delay(_pause, time, cancellationToken);
        }
    }

    private AsyncServiceScope Scope()
    {
        var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System("large restaurant"));
        scope.ServiceProvider.GetRequiredService<DatabaseLoginContext>().UsePlatform();
        return scope;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Name} is in the catalog already")]
    private partial void LogKnown(string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Waiting for the summaries of the large restaurant")]
    private partial void LogWaiting();

    [LoggerMessage(Level = LogLevel.Information, Message = "{Name} is ready, in its own database")]
    private partial void LogAdded(string name);
}
