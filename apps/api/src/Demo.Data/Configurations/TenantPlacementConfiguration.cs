using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class TenantPlacementConfiguration : IEntityTypeConfiguration<TenantPlacement>
{
    public void Configure(EntityTypeBuilder<TenantPlacement> builder)
    {
        builder.ToTable(nameof(TenantPlacement), Schemas.Platform);

        builder.HasKey(placement => placement.TenantId);
        builder.HasOne<Tenant>().WithOne().HasForeignKey<TenantPlacement>(placement => placement.TenantId);

        builder.Property(placement => placement.DatabaseKey).HasMaxLength(32).IsUnicode(false);
        builder.Property(placement => placement.Region).HasMaxLength(32).IsUnicode(false);
    }
}
