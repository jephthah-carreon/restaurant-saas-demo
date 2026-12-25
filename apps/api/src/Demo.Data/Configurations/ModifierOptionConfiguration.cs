using Demo.Platform.Menus;
using Demo.Platform.Taxes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class ModifierOptionConfiguration : IEntityTypeConfiguration<ModifierOption>
{
    public void Configure(EntityTypeBuilder<ModifierOption> builder)
    {
        builder.ToTable(nameof(ModifierOption), Schemas.App, table =>
        {
            table.HasCheckConstraint("CK_ModifierOption_PriceDelta", "[PriceDelta] >= 0");
            table.HasCheckConstraint("CK_ModifierOption_OneTaxCategory", "[LinkedMenuItemId] IS NULL OR [TaxCategoryId] IS NULL");
        });

        builder.Property(option => option.Name).HasMaxLength(ModifierOption.MaxNameLength);
        builder.Property(option => option.PriceDelta).HasPrecision(12, 2);

        builder.HasIndex(option => new { option.TenantId, option.ModifierGroupId });
        builder.HasOne<ModifierGroup>().WithMany()
            .HasForeignKey(option => new { option.TenantId, option.ModifierGroupId })
            .HasPrincipalKey(modifierGroup => new { modifierGroup.TenantId, modifierGroup.Id })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(option => new { option.TenantId, option.TaxCategoryId });
        builder.HasOne<TaxCategory>().WithMany()
            .HasForeignKey(option => new { option.TenantId, option.TaxCategoryId })
            .HasPrincipalKey(taxCategory => new { taxCategory.TenantId, taxCategory.Id })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(option => new { option.TenantId, option.LinkedMenuItemId });
        builder.HasOne<MenuItem>().WithMany()
            .HasForeignKey(option => new { option.TenantId, option.LinkedMenuItemId })
            .HasPrincipalKey(item => new { item.TenantId, item.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
