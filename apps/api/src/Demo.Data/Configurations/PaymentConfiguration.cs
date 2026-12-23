using Demo.Platform.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable(nameof(Payment), Schemas.App, table =>
            table.HasCheckConstraint("CK_Payment_AmountMinor", "[AmountMinor] >= 0"));

        builder.Property(payment => payment.Provider).HasMaxLength(Payment.MaxProviderLength).IsUnicode(false);
        builder.Property(payment => payment.ProviderPaymentId).HasMaxLength(Payment.MaxProviderPaymentIdLength).IsUnicode(false);
        builder.Property(payment => payment.Method).HasMaxLength(Payment.MaxMethodLength).IsUnicode(false);
        builder.Property(payment => payment.CardBrand).HasMaxLength(Payment.MaxMethodLength).IsUnicode(false);
        builder.Property(payment => payment.CardLast4).HasMaxLength(Payment.Last4Length).IsUnicode(false).IsFixedLength();
        // Not led by the tenant: a webhook knows only the provider's id, and finds the tenant by it.
        builder.HasIndex(payment => new { payment.Provider, payment.ProviderPaymentId }).IsUnique()
            .HasFilter("[ProviderPaymentId] IS NOT NULL");
    }
}
