using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class TenantHostConfiguration : IEntityTypeConfiguration<TenantHost>
{
    public void Configure(EntityTypeBuilder<TenantHost> builder)
    {
        builder.ToTable(nameof(TenantHost), Schemas.Platform);

        builder.Property(host => host.Host).HasMaxLength(TenantHost.MaxHostLength).IsUnicode(false);
        builder.HasIndex(host => host.Host).IsUnique();
        builder.HasIndex(host => host.TenantId).IsUnique().HasFilter("[IsPrimary] = 1");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(host => host.TenantId).OnDelete(DeleteBehavior.NoAction);
    }
}
