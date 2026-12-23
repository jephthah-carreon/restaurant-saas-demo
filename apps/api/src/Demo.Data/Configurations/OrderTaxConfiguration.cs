using Demo.Platform.Ordering;
using Demo.Platform.Taxes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class OrderTaxConfiguration : IEntityTypeConfiguration<OrderTax>
{
    public void Configure(EntityTypeBuilder<OrderTax> builder)
    {
        builder.ToTable(nameof(OrderTax), Schemas.App, table =>
        {
            table.HasCheckConstraint("CK_OrderTax_Rate", "[Rate] BETWEEN 0 AND 1");
            table.HasCheckConstraint("CK_OrderTax_Amounts", "[TaxableMinor] >= 0 AND [TaxMinor] >= 0");
        });

        builder.Property(tax => tax.Code).HasMaxLength(TaxComponent.MaxCodeLength).IsUnicode(false);
        builder.Property(tax => tax.Name).HasMaxLength(TaxComponent.MaxNameLength);
        builder.Property(tax => tax.Rate).HasPrecision(7, 6);
        builder.HasIndex(tax => new { tax.TenantId, tax.OrderId, tax.Code }).IsUnique();
    }
}

internal sealed class OrderLineTaxConfiguration : IEntityTypeConfiguration<OrderLineTax>
{
    public void Configure(EntityTypeBuilder<OrderLineTax> builder)
    {
        builder.ToTable(nameof(OrderLineTax), Schemas.App, table =>
            table.HasCheckConstraint("CK_OrderLineTax_Amounts", "[TaxableMinor] >= 0 AND [TaxMinor] >= 0"));

        builder.HasKey(share => new { share.TenantId, share.OrderLineId, share.OrderTaxId });
        builder.BelongsToInOrder(nameof(OrderLineTax.OrderTaxId), share => share.OrderTax);
    }
}
