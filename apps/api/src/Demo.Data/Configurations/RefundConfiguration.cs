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
            table.HasCheckConstraint(
                "CK_Refund_Amounts", "[AmountMinor] > 0 AND [TipMinor] >= 0 AND [TaxMinor] >= 0 AND [TipMinor] + [TaxMinor] <= [AmountMinor]"));

        builder.Property(refund => refund.ProviderRefundId).HasMaxLength(Payment.MaxProviderPaymentIdLength).IsUnicode(false);
        builder.Property(refund => refund.Note).HasMaxLength(Refund.MaxNoteLength);
        builder.HasIndex(refund => new { refund.TenantId, refund.PaymentId, refund.ProviderRefundId }).IsUnique()
            .HasFilter("[ProviderRefundId] IS NOT NULL");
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
            table.HasCheckConstraint("CK_RefundLine_Quantity", "[Quantity] >= 1");
            table.HasCheckConstraint("CK_RefundLine_Amounts", "[TaxMinor] >= 0 AND [AmountMinor] >= [TaxMinor]");
        });

        builder.HasKey(line => new { line.TenantId, line.RefundId, line.OrderLineId });
        builder.BelongsToInOrder<RefundLine, OrderLine>(nameof(RefundLine.OrderLineId));
    }
}
