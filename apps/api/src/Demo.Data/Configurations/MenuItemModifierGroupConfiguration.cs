using Demo.Platform.Menus;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class MenuItemModifierGroupConfiguration : IEntityTypeConfiguration<MenuItemModifierGroup>
{
    public void Configure(EntityTypeBuilder<MenuItemModifierGroup> builder)
    {
        builder.ToTable(nameof(MenuItemModifierGroup), Schemas.App, table =>
        {
            table.HasCheckConstraint("CK_MenuItemModifierGroup_MinSelections", "[MinSelections] >= 0");
            table.HasCheckConstraint("CK_MenuItemModifierGroup_MaxSelections", "[MaxSelections] >= 1 AND [MaxSelections] >= [MinSelections]");
        });

        builder.HasKey(link => new { link.TenantId, link.MenuItemId, link.ModifierGroupId });
        builder.HasOne<MenuItem>().WithMany()
            .HasForeignKey(link => new { link.TenantId, link.MenuItemId })
            .HasPrincipalKey(menuItem => new { menuItem.TenantId, menuItem.Id })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(link => new { link.TenantId, link.ModifierGroupId });
        builder.HasOne<ModifierGroup>().WithMany()
            .HasForeignKey(link => new { link.TenantId, link.ModifierGroupId })
            .HasPrincipalKey(modifierGroup => new { modifierGroup.TenantId, modifierGroup.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
