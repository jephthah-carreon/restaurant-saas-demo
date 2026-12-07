using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        builder.ToTable(nameof(Store), Schemas.App);

        builder.Property(store => store.Slug).HasMaxLength(63).IsUnicode(false);
        builder.HasIndex(store => new { store.TenantId, store.Slug }).IsUnique();
        builder.Property(store => store.Name).HasMaxLength(200);
        builder.Property(store => store.TimeZone).HasMaxLength(64).IsUnicode(false);
    }
}
