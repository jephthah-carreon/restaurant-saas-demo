using Demo.Platform.Menus;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class MenuImageConfiguration : IEntityTypeConfiguration<MenuImage>
{
    public void Configure(EntityTypeBuilder<MenuImage> builder)
    {
        builder.ToTable(nameof(MenuImage), Schemas.App);

        builder.HasIndex(image => new { image.TenantId, image.UnusedSinceUtc }).HasFilter("[UnusedSinceUtc] IS NOT NULL");
    }
}
