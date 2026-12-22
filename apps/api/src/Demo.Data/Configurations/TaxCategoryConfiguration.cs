using Demo.Platform.Taxes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class TaxCategoryConfiguration : IEntityTypeConfiguration<TaxCategory>
{
    public void Configure(EntityTypeBuilder<TaxCategory> builder)
    {
        builder.ToTable(nameof(TaxCategory), Schemas.App);

        builder.Property(category => category.Name).HasMaxLength(TaxCategory.MaxNameLength);
        builder.HasIndex(category => new { category.TenantId, category.Kind }).IsUnique();
    }
}
