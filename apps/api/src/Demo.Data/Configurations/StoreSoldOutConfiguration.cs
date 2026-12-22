using Demo.Platform.Access;
using Demo.Platform.Menus;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class StoreSoldOutConfiguration : IEntityTypeConfiguration<StoreSoldOut>
{
    public void Configure(EntityTypeBuilder<StoreSoldOut> builder)
    {
        builder.ToTable(nameof(StoreSoldOut), Schemas.App, table => table.HasCheckConstraint(
            "CK_StoreSoldOut_ItemOrOption",
            "([MenuItemId] IS NULL AND [ModifierOptionId] IS NOT NULL) OR ([MenuItemId] IS NOT NULL AND [ModifierOptionId] IS NULL)"));

        builder.HasIndex(row => new { row.TenantId, row.StoreId, row.MenuItemId }).IsUnique().HasFilter("[MenuItemId] IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.StoreId, row.ModifierOptionId }).IsUnique().HasFilter("[ModifierOptionId] IS NOT NULL");
        builder.HasOne<Store>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.StoreId })
            .HasPrincipalKey(store => new { store.TenantId, store.Id })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(row => new { row.TenantId, row.MenuItemId });
        builder.HasOne<MenuItem>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.MenuItemId })
            .HasPrincipalKey(menuItem => new { menuItem.TenantId, menuItem.Id })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(row => new { row.TenantId, row.ModifierOptionId });
        builder.HasOne<ModifierOption>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.ModifierOptionId })
            .HasPrincipalKey(option => new { option.TenantId, option.Id })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(row => new { row.TenantId, row.SetByMembershipId });
        builder.HasOne<Membership>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.SetByMembershipId })
            .HasPrincipalKey(membership => new { membership.TenantId, membership.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
