using Demo.Platform.Menus;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class StoreModifierOptionConfiguration : IEntityTypeConfiguration<StoreModifierOption>
{
    public void Configure(EntityTypeBuilder<StoreModifierOption> builder)
    {
        builder.ToTable(nameof(StoreModifierOption), Schemas.App, table => table.HasCheckConstraint("CK_StoreModifierOption_PriceDelta", "[PriceDelta] >= 0"));

        builder.Property(row => row.PriceDelta).HasPrecision(12, 2);

        builder.HasIndex(row => new { row.TenantId, row.StoreId, row.ModifierOptionId }).IsUnique();
        builder.HasOne<Store>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.StoreId })
            .HasPrincipalKey(store => new { store.TenantId, store.Id })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(row => new { row.TenantId, row.ModifierOptionId });
        builder.HasOne<ModifierOption>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.ModifierOptionId })
            .HasPrincipalKey(option => new { option.TenantId, option.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
