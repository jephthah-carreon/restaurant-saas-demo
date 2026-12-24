using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class DemoSlotConfiguration : IEntityTypeConfiguration<DemoSlot>
{
    public void Configure(EntityTypeBuilder<DemoSlot> builder)
    {
        builder.ToTable(nameof(DemoSlot), Schemas.Platform);

        builder.HasKey(slot => slot.Slug);
        builder.Property(slot => slot.Slug).HasMaxLength(63).IsUnicode(false);
        builder.HasIndex(slot => slot.TenantId).IsUnique();
        builder.HasOne<Tenant>().WithOne().HasForeignKey<DemoSlot>(slot => slot.TenantId).OnDelete(DeleteBehavior.NoAction);
    }
}
