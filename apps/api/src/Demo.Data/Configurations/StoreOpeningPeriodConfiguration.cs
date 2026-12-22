using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class StoreOpeningPeriodConfiguration : IEntityTypeConfiguration<StoreOpeningPeriod>
{
    public void Configure(EntityTypeBuilder<StoreOpeningPeriod> builder)
    {
        builder.ToTable(nameof(StoreOpeningPeriod), Schemas.App);

        builder.Property(period => period.OpensAt).HasPrecision(0);
        builder.Property(period => period.ClosesAt).HasPrecision(0);
        builder.HasIndex(period => new { period.TenantId, period.StoreId, period.Day, period.OpensAt }).IsUnique();
        builder.HasOne<Store>().WithMany()
            .HasForeignKey(period => new { period.TenantId, period.StoreId })
            .HasPrincipalKey(store => new { store.TenantId, store.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
