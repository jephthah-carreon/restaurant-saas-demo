using Demo.Platform.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class ProcessedWebhookConfiguration : IEntityTypeConfiguration<ProcessedWebhook>
{
    public void Configure(EntityTypeBuilder<ProcessedWebhook> builder)
    {
        builder.ToTable(nameof(ProcessedWebhook), Schemas.Operations);

        builder.HasKey(webhook => new { webhook.Provider, webhook.ExternalEventId });
        builder.Property(webhook => webhook.Provider).HasMaxLength(ProcessedWebhook.MaxProviderLength).IsUnicode(false);
        builder.Property(webhook => webhook.ExternalEventId).HasMaxLength(ProcessedWebhook.MaxExternalEventIdLength).IsUnicode(false);
        builder.Property(webhook => webhook.PayloadHash).HasMaxLength(32).IsFixedLength();
    }
}
