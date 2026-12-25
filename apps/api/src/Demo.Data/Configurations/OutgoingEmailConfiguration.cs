using Demo.Platform.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class OutgoingEmailConfiguration : IEntityTypeConfiguration<OutgoingEmail>
{
    public void Configure(EntityTypeBuilder<OutgoingEmail> builder)
    {
        builder.ToTable(nameof(OutgoingEmail), Schemas.Operations);

        builder.Property(email => email.Id).ValueGeneratedNever();
        builder.Property(email => email.To).HasMaxLength(OutgoingEmail.MaxToLength);
        builder.Property(email => email.Subject).HasMaxLength(OutgoingEmail.MaxSubjectLength);
        builder.Property(email => email.Sender).HasMaxLength(OutgoingEmail.MaxSenderLength).IsUnicode(false);
        builder.Property(email => email.ProviderMessageId).HasMaxLength(OutgoingEmail.MaxProviderMessageIdLength).IsUnicode(false);
        builder.Property(email => email.LastError).HasMaxLength(OutgoingEmail.MaxErrorLength);

        builder.HasIndex(email => new { email.TenantId, email.NextAttemptAtUtc })
            .HasFilter("[Status] = 'Pending'")
            .HasDatabaseName("IX_OutgoingEmail_Pending");
        builder.HasIndex(email => new { email.TenantId, email.OrderId }).HasFilter("[OrderId] IS NOT NULL").IsCreatedOnline();
    }
}
