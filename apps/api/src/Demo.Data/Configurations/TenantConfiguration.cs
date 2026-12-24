using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable(nameof(Tenant), Schemas.Platform);

        builder.Property(tenant => tenant.Slug).HasMaxLength(63).IsUnicode(false);
        builder.HasIndex(tenant => tenant.Slug).IsUnique();
        builder.Property(tenant => tenant.Name).HasMaxLength(200);
        builder.Property(tenant => tenant.Currency).HasMaxLength(3).IsFixedLength().IsUnicode(false);
        builder.Property(tenant => tenant.TimeZone).HasMaxLength(64).IsUnicode(false);
        builder.Property(tenant => tenant.PlanKey).HasMaxLength(PlanConfiguration.KeyLength).IsUnicode(false).HasDefaultValue(PlanKeys.Standard);
        builder.HasOne<Plan>().WithMany().HasForeignKey(tenant => tenant.PlanKey).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(tenant => tenant.VisitorId).IsUnique();
        builder.PrimitiveCollection(tenant => tenant.DisabledFeatures).HasDefaultValueSql("N'[]'");
    }
}
