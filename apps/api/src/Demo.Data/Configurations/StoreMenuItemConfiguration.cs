using Demo.Platform.Menus;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class StoreMenuItemConfiguration : IEntityTypeConfiguration<StoreMenuItem>
{
    public void Configure(EntityTypeBuilder<StoreMenuItem> builder)
    {
        builder.ToTable(nameof(StoreMenuItem), Schemas.App, table => table.HasCheckConstraint("CK_StoreMenuItem_Price", "[Price] >= 0"));

        builder.Property(row => row.Price).HasPrecision(12, 2);

        builder.HasIndex(row => new { row.TenantId, row.StoreId, row.MenuItemId }).IsUnique();
        builder.HasOne<Store>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.StoreId })
            .HasPrincipalKey(store => new { store.TenantId, store.Id })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(row => new { row.TenantId, row.MenuItemId });
        builder.HasOne<MenuItem>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.MenuItemId })
            .HasPrincipalKey(menuItem => new { menuItem.TenantId, menuItem.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
