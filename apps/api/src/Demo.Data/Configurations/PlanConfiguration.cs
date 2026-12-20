using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
    public const int KeyLength = 32;

    public void Configure(EntityTypeBuilder<Plan> builder)
    {
        builder.ToTable(nameof(Plan), Schemas.Platform);

        builder.HasKey(plan => plan.Key);
        builder.Property(plan => plan.Key).HasMaxLength(KeyLength).IsUnicode(false);
        builder.Property(plan => plan.Name).HasMaxLength(100);
    }
}
