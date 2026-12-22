using Demo.Platform.Menus;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable(nameof(Category), Schemas.App);

        builder.Property(category => category.Name).HasMaxLength(Category.MaxNameLength);
        builder.HasIndex(category => new { category.TenantId, category.MenuId });
        builder.HasOne<Menu>().WithMany()
            .HasForeignKey(category => new { category.TenantId, category.MenuId })
            .HasPrincipalKey(menu => new { menu.TenantId, menu.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
