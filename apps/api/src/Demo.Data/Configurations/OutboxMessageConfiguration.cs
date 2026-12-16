using Demo.Platform.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable(nameof(OutboxMessage), Schemas.Operations);

        builder.Property(message => message.Id).ValueGeneratedNever();
        builder.Property(message => message.MessageType).HasMaxLength(OutboxMessage.MaxMessageTypeLength).IsUnicode(false);
        builder.Property(message => message.TraceId).HasMaxLength(64).IsUnicode(false);
        builder.Property(message => message.LastError).HasMaxLength(OutboxMessage.MaxErrorLength);

        builder.HasIndex(message => message.NextAttemptAtUtc)
            .HasFilter("[ProcessedAtUtc] IS NULL AND [DeadAtUtc] IS NULL")
            .HasDatabaseName("IX_OutboxMessage_Pending");
    }
}
