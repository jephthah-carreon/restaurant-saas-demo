using Demo.Data;
using Demo.IntegrationTests.Seed;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Taxes;

/// <summary>Each seeded store's taxes (D10.5), and what the tables refuse.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class TaxTableTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        await SeedRows.SeedAsync(sql);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("harbor-grill", "chicago", 0.12, 0.15, null, null)]
    [InlineData("harbor-grill", "austin", 0.0825, 0.0825, null, null)]
    [InlineData("sunrise", "sydney", 0.10, 0.10, "ABN", "00 000 000 000")]
    public async Task Each_seeded_store_starts_with_its_places_rates(string tenant, string store, decimal food, decimal softDrink, string? taxIdLabel, string? taxId)
    {
        await InTenantAsync(tenant, async db =>
        {
            var storeId = await StoreIdAsync(db, store);
            var rates = TaxComponent.InForce(await db.TaxComponents.Where(rate => rate.StoreId == storeId).ToListAsync(Ct), new DateOnly(2026, 12, 23));

            rates.Where(rate => rate.AppliesTo.Contains(TaxCategoryKind.PreparedFood)).Sum(rate => rate.Rate).ShouldBe(food);
            rates.Where(rate => rate.AppliesTo.Contains(TaxCategoryKind.SoftDrink)).Sum(rate => rate.Rate).ShouldBe(softDrink);
            rates.ShouldAllBe(rate => rate.SourceUrl != null && rate.CheckedOn != null);
            var profile = await db.TaxProfiles.SingleAsync(row => row.StoreId == storeId, Ct);
            (profile.TaxIdLabel, profile.TaxId).ShouldBe((taxIdLabel, taxId));
        });
    }

    [Fact]
    public async Task Seeding_again_keeps_edited_rates()
    {
        await InTenantAsync("harbor-grill", async db =>
        {
            var rate = await db.TaxComponents.AsTracking().SingleAsync(row => row.Code == "TX_SALES", Ct);
            rate.Rate = 0.08m;
            db.TaxComponents.RemoveRange(await db.TaxComponents.AsTracking().Where(row => row.Code == "MPEA_FOOD").ToListAsync(Ct));
            await db.SaveChangesAsync(Ct);
        });

        await SeedRows.SeedAsync(sql);

        await InTenantAsync("harbor-grill", async db =>
        {
            (await db.TaxComponents.Where(row => row.Code == "TX_SALES").Select(row => row.Rate).ToListAsync(Ct)).ShouldBe([0.08m]);
            (await db.TaxComponents.AnyAsync(row => row.Code == "MPEA_FOOD", Ct)).ShouldBeFalse();
        });
    }

    [Fact]
    public async Task A_store_seeded_before_it_had_taxes_gets_them_on_the_next_seed()
    {
        await InTenantAsync("harbor-grill", async db =>
        {
            db.TaxComponents.RemoveRange(await db.TaxComponents.AsTracking().ToListAsync(Ct));
            db.TaxProfiles.RemoveRange(await db.TaxProfiles.AsTracking().ToListAsync(Ct));
            await db.SaveChangesAsync(Ct);
        });

        await SeedRows.SeedAsync(sql);

        await InTenantAsync("harbor-grill", async db =>
        {
            (await db.TaxProfiles.CountAsync(Ct)).ShouldBe(2);
            (await db.TaxComponents.CountAsync(Ct)).ShouldBe(6);
        });
    }

    [Theory]
    [InlineData(-0.01, 0, "CK_TaxComponent_Rate")]
    [InlineData(1.01, 0, "CK_TaxComponent_Rate")]
    [InlineData(0.01, 1, "CK_TaxComponent_EffectiveUntil")]
    public async Task A_rate_outside_its_limits_is_refused(decimal value, int endsAfterDays, string constraint)
    {
        await InTenantAsync("harbor-grill", async db =>
        {
            var from = new DateOnly(2027, 1, 1);
            db.TaxComponents.Add(NewRate(await StoreIdAsync(db, "austin"), "EXTRA", value, from, endsAfterDays == 0 ? null : from));

            (await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct))).InnerException!.Message.ShouldContain(constraint);
        });
    }

    [Fact]
    public async Task A_tax_has_one_rate_from_a_date()
    {
        await InTenantAsync("harbor-grill", async db =>
        {
            var storeId = await StoreIdAsync(db, "austin");
            var from = new DateOnly(2027, 1, 1);
            db.TaxComponents.AddRange(NewRate(storeId, "EXTRA", 0.01m, from), NewRate(storeId, "EXTRA", 0.02m, from));

            (await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct))).InnerException.ShouldBeOfType<SqlException>().Number.ShouldBe(2601);
        });
    }

    private static TaxComponent NewRate(Guid storeId, string code, decimal rate, DateOnly from, DateOnly? until = null) => new()
    {
        StoreId = storeId,
        Code = code,
        Name = code,
        Rate = rate,
        AppliesTo = [TaxCategoryKind.PreparedFood],
        EffectiveFrom = from,
        EffectiveUntil = until,
    };

    private static Task<Guid> StoreIdAsync(DemoDbContext db, string slug) =>
        db.Stores.Where(store => store.Slug == slug).Select(store => store.Id).SingleAsync(Ct);

    private async Task InTenantAsync(string slug, Func<DemoDbContext, Task> work)
    {
        var tenantId = await SeedRows.TenantIdAsync(sql, slug);
        await using var services = SeedRows.Services(sql);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System("test"));
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
