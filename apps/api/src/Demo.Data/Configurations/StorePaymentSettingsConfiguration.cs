using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class StorePaymentSettingsConfiguration : IEntityTypeConfiguration<StorePaymentSettings>
{
    public void Configure(EntityTypeBuilder<StorePaymentSettings> builder)
    {
        builder.ToTable(nameof(StorePaymentSettings), Schemas.App);

        builder.Property(settings => settings.SurchargeName).HasMaxLength(StorePaymentSettings.MaxSurchargeNameLength);
        builder.Property(settings => settings.SurchargePercent).HasPrecision(5, 2);
        builder.HasIndex(settings => new { settings.TenantId, settings.StoreId }).IsUnique();
        builder.HasOne<Store>().WithMany()
            .HasForeignKey(settings => new { settings.TenantId, settings.StoreId })
            .HasPrincipalKey(store => new { store.TenantId, store.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
