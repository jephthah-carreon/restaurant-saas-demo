using Demo.Platform.Menus;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class MenuConfiguration : IEntityTypeConfiguration<Menu>
{
    public void Configure(EntityTypeBuilder<Menu> builder)
    {
        builder.ToTable(nameof(Menu), Schemas.App);

        builder.Property(menu => menu.Name).HasMaxLength(Menu.MaxNameLength);
        builder.HasIndex(menu => new { menu.TenantId, menu.Name }).IsUnique();
    }
}
