using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class RefundConfiguration : IEntityTypeConfiguration<Refund>
{
    public void Configure(EntityTypeBuilder<Refund> builder)
    {
        builder.ToTable(nameof(Refund), Schemas.App, table =>
        {
            table.HasCheckConstraint(
                "CK_Refund_Amounts", "[AmountMinor] > 0 AND [TipMinor] >= 0 AND [TaxMinor] >= 0 AND [TipMinor] + [TaxMinor] <= [AmountMinor]");
            table.HasCheckConstraint("CK_Refund_LocalHour", "[LocalHour] BETWEEN 0 AND 23");
        });

        builder.Property(refund => refund.ProviderRefundId).HasMaxLength(Payment.MaxProviderPaymentIdLength).IsUnicode(false);
        builder.Property(refund => refund.Note).HasMaxLength(Refund.MaxNoteLength);
        builder.HasIndex(refund => new { refund.TenantId, refund.PaymentId, refund.ProviderRefundId }).IsUnique()
            .HasFilter("[ProviderRefundId] IS NOT NULL");
        builder.HasIndex(refund => new { refund.TenantId, refund.BusinessDate })
            .IncludeProperties(refund => new { refund.OrderId, refund.LocalHour, refund.Status, refund.Reason, refund.TaxMinor, refund.TipMinor })
            .IsCreatedOnline();
        builder.HasIndex(refund => refund.RowVersion).IncludeProperties(refund => new { refund.TenantId, refund.OrderId, refund.BusinessDate }).IsCreatedOnline();
        builder.BelongsToInOrder<Refund, Payment>(nameof(Refund.PaymentId));
        builder.HasInOrder(refund => refund.Lines, nameof(RefundLine.RefundId));
    }
}

internal sealed class RefundLineConfiguration : IEntityTypeConfiguration<RefundLine>
{
    public void Configure(EntityTypeBuilder<RefundLine> builder)
    {
        builder.ToTable(nameof(RefundLine), Schemas.App, table =>
        {
            table.HasCheckConstraint("CK_RefundLine_Quantity", "[Quantity] >= 0");
            table.HasCheckConstraint("CK_RefundLine_Amounts", "[TaxMinor] >= 0 AND [AmountMinor] >= [TaxMinor]");
        });

        builder.HasKey(line => new { line.TenantId, line.RefundId, line.OrderLineId });
        builder.BelongsToInOrder<RefundLine, OrderLine>(nameof(RefundLine.OrderLineId));
        builder.HasMany(line => line.Taxes).WithOne()
            .HasForeignKey(share => new { share.TenantId, share.RefundId, share.OrderLineId })
            .OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class RefundLineTaxConfiguration : IEntityTypeConfiguration<RefundLineTax>
{
    public void Configure(EntityTypeBuilder<RefundLineTax> builder)
    {
        builder.ToTable(nameof(RefundLineTax), Schemas.App, table => table.HasCheckConstraint("CK_RefundLineTax_TaxMinor", "[TaxMinor] >= 0"));

        builder.HasKey(share => new { share.TenantId, share.RefundId, share.OrderLineId, share.OrderTaxId });
        builder.BelongsToInOrder<RefundLineTax, OrderTax>(nameof(RefundLineTax.OrderTaxId));
    }
}
