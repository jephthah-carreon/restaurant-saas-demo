using Demo.Platform.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class PaymentAccountConfiguration : IEntityTypeConfiguration<PaymentAccount>
{
    public void Configure(EntityTypeBuilder<PaymentAccount> builder)
    {
        builder.ToTable(nameof(PaymentAccount), Schemas.Platform);

        builder.Property(account => account.Provider).HasMaxLength(32).IsUnicode(false);
        builder.Property(account => account.ProviderAccountId).HasMaxLength(64).IsUnicode(false);
        builder.Property(account => account.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();
        builder.Property(account => account.ApiVersion).HasMaxLength(32).IsUnicode(false);
        builder.Property(account => account.SecretKeyRef).HasMaxLength(PaymentAccount.MaxRefLength).IsUnicode(false);
        builder.Property(account => account.WebhookSecretRef).HasMaxLength(PaymentAccount.MaxRefLength).IsUnicode(false);

        builder.HasIndex(account => account.Market).IsUnique();
    }
}
