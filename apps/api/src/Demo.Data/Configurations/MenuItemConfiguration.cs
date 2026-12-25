using Demo.Platform.Menus;
using Demo.Platform.Taxes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class MenuItemConfiguration : IEntityTypeConfiguration<MenuItem>
{
    public void Configure(EntityTypeBuilder<MenuItem> builder)
    {
        builder.ToTable(nameof(MenuItem), Schemas.App, table =>
        {
            table.HasCheckConstraint("CK_MenuItem_BasePrice", "[BasePrice] >= 0");
            table.HasCheckConstraint("CK_MenuItem_OneImage", "[ImageId] IS NULL OR [PresetImageKey] IS NULL");
            table.HasCheckConstraint("CK_MenuItem_MealUpgradeComboId", "[MealUpgradeComboId] IS NULL OR [Kind] = 'Standard'");
        });

        builder.Property(item => item.Kind).HasDefaultValue(MenuItemKind.Standard);
        builder.Property(item => item.Name).HasMaxLength(MenuItem.MaxNameLength);
        builder.Property(item => item.Description).HasMaxLength(MenuItem.MaxDescriptionLength);
        builder.Property(item => item.PresetImageKey).HasMaxLength(MenuItem.MaxPresetImageKeyLength);
        builder.Property(item => item.BasePrice).HasPrecision(12, 2);
        builder.PrimitiveCollection(item => item.DietaryTags).ElementType(tag => tag.HasConversion<string>());

        builder.HasIndex(item => new { item.TenantId, item.TaxCategoryId });
        builder.HasOne<TaxCategory>().WithMany()
            .HasForeignKey(item => new { item.TenantId, item.TaxCategoryId })
            .HasPrincipalKey(taxCategory => new { taxCategory.TenantId, taxCategory.Id })
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<MenuImage>().WithMany()
            .HasForeignKey(item => new { item.TenantId, item.ImageId })
            .HasPrincipalKey(image => new { image.TenantId, image.Id })
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<MenuItem>().WithMany()
            .HasForeignKey(item => new { item.TenantId, item.MealUpgradeComboId })
            .HasPrincipalKey(combo => new { combo.TenantId, combo.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
