using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class StoreOrderingSettingsConfiguration : IEntityTypeConfiguration<StoreOrderingSettings>
{
    public void Configure(EntityTypeBuilder<StoreOrderingSettings> builder)
    {
        builder.ToTable(nameof(StoreOrderingSettings), Schemas.App, table =>
        {
            table.HasCheckConstraint("CK_StoreOrderingSettings_WebScheduledPickup", "[WebScheduledPickup] = 0 OR [WebPickup] = 1");
            table.HasCheckConstraint("CK_StoreOrderingSettings_PrepMinutes", "[PrepMinutes] BETWEEN 5 AND 120");
            table.HasCheckConstraint("CK_StoreOrderingSettings_SlotMinutes", "[SlotMinutes] IN (10, 15, 20, 30, 60)");
            table.HasCheckConstraint("CK_StoreOrderingSettings_OrdersPerSlot", "[OrdersPerSlot] BETWEEN 1 AND 100");
        });

        builder.HasIndex(settings => new { settings.TenantId, settings.StoreId }).IsUnique();
        builder.HasOne<Store>().WithMany()
            .HasForeignKey(settings => new { settings.TenantId, settings.StoreId })
            .HasPrincipalKey(store => new { store.TenantId, store.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
