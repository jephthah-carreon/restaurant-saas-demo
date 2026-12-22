using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class TaxProfileConfiguration : IEntityTypeConfiguration<TaxProfile>
{
    public void Configure(EntityTypeBuilder<TaxProfile> builder)
    {
        builder.ToTable(nameof(TaxProfile), Schemas.App);

        builder.Property(profile => profile.TaxIdLabel).HasMaxLength(TaxProfile.MaxTaxIdLabelLength);
        builder.Property(profile => profile.TaxId).HasMaxLength(TaxProfile.MaxTaxIdLength);
        builder.Property(profile => profile.ReceiptTitle).HasMaxLength(TaxProfile.MaxReceiptTitleLength);
        builder.HasAlternateKey(profile => new { profile.TenantId, profile.StoreId });
        builder.HasOne<Store>().WithOne()
            .HasForeignKey<TaxProfile>(profile => new { profile.TenantId, profile.StoreId })
            .HasPrincipalKey<Store>(store => new { store.TenantId, store.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
