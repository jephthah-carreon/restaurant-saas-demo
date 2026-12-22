using Demo.Platform.Menus;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class CategoryItemConfiguration : IEntityTypeConfiguration<CategoryItem>
{
    public void Configure(EntityTypeBuilder<CategoryItem> builder)
    {
        builder.ToTable(nameof(CategoryItem), Schemas.App);

        builder.HasKey(link => new { link.TenantId, link.CategoryId, link.MenuItemId });
        builder.HasOne<Category>().WithMany()
            .HasForeignKey(link => new { link.TenantId, link.CategoryId })
            .HasPrincipalKey(category => new { category.TenantId, category.Id })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(link => new { link.TenantId, link.MenuItemId });
        builder.HasOne<MenuItem>().WithMany()
            .HasForeignKey(link => new { link.TenantId, link.MenuItemId })
            .HasPrincipalKey(menuItem => new { menuItem.TenantId, menuItem.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
