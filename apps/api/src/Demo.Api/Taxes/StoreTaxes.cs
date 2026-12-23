using Demo.Api.Access;
using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Taxes;

/// <summary>A store with its tax rows, tracked, and the date it is there.</summary>
internal sealed class StoreTaxes
{
    public required Store Store { get; init; }

    public required DateOnly Today { get; init; }

    /// <summary>Whether every visitor of the demo sees what is typed here.</summary>
    public required bool IsShared { get; init; }

    /// <summary><see langword="null"/> until the store starts from a preset.</summary>
    public required TaxProfile? Profile { get; set; }

    public required List<TaxComponent> Rates { get; init; }

    /// <summary>The presets for the store's market and the restaurant's currency.</summary>
    public required IReadOnlyList<TaxPreset> Presets { get; init; }

    public byte[] Version => Profile?.RowVersion ?? new byte[8];

    public static async Task<StoreTaxes?> FindAsync(
        DemoDbContext db, MemberAccess? member, Guid storeId, TimeProvider time, CancellationToken cancellationToken)
    {
        if (await db.StoresOf(member).AsNoTracking().SingleOrDefaultAsync(row => row.Id == storeId, cancellationToken) is not { } store)
        {
            return null;
        }

        var tenant = await db.Tenants.Where(row => row.Id == store.TenantId).Select(row => new { row.Currency, row.IsSeeded }).SingleAsync(cancellationToken);
        return new StoreTaxes
        {
            Store = store,
            IsShared = tenant.IsSeeded,
            Today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(time.GetUtcNow().UtcDateTime, TimeZoneInfo.FindSystemTimeZoneById(store.TimeZone))),
            Profile = await db.TaxProfiles.AsTracking().SingleOrDefaultAsync(row => row.StoreId == storeId, cancellationToken),
            Rates = await db.TaxComponents.AsTracking().Where(row => row.StoreId == storeId).ToListAsync(cancellationToken),
            Presets = [.. TaxPresets.All.Where(preset => preset.Market == store.TaxMarket && preset.Currency == tenant.Currency)],
        };
    }

    /// <summary>The taxes the store charges today or will charge, in the order receipts list them.</summary>
    public IReadOnlyList<ActiveTax> Active()
    {
        var current = TaxComponent.InForce(Rates, Today).ToDictionary(row => row.Code);
        var scheduled = Rates.Where(row => row.EffectiveFrom > Today).ToLookup(row => row.Code);
        return
        [
            .. from code in current.Keys.Union(scheduled.Select(rows => rows.Key))
               let later = scheduled[code].OrderBy(row => row.EffectiveFrom).ToList()
               let now = current.GetValueOrDefault(code)
               let first = now ?? later[0]
               orderby first.SortOrder, code
               select new ActiveTax(code, first.Name, now, later),
        ];
    }
}

/// <summary>A tax with what applies today and the changes still to come.</summary>
internal sealed record ActiveTax(string Code, string Name, TaxComponent? Current, IReadOnlyList<TaxComponent> Scheduled);
