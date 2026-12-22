using Demo.Data.Audit;
using Demo.Platform.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class AuditLogEntryConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    public void Configure(EntityTypeBuilder<AuditLogEntry> builder)
    {
        builder.ToTable("AuditLog", Schemas.Audit);

        builder.Property(entry => entry.Id).ValueGeneratedNever();
        builder.Property(entry => entry.ActorName).HasMaxLength(200);
        builder.Property(entry => entry.IpAddress).HasMaxLength(45).IsUnicode(false);
        builder.Property(entry => entry.UserAgent).HasMaxLength(512);
        builder.Property(entry => entry.TraceId).HasMaxLength(64).IsUnicode(false);
        builder.Property(entry => entry.Action).HasMaxLength(AuditLimits.Action).IsUnicode(false);
        builder.Property(entry => entry.EntityType).HasMaxLength(AuditLimits.EntityType).IsUnicode(false);
        builder.Property(entry => entry.EntityKey).HasMaxLength(AuditLimits.EntityKey);
        builder.Property(entry => entry.Reason).HasMaxLength(AuditLimits.Reason);
        builder.Property(entry => entry.PrevHash).HasMaxLength(32).IsFixedLength();
        builder.Property(entry => entry.Hash).HasMaxLength(32).IsFixedLength();
        builder.Property(entry => entry.KeyId).HasMaxLength(32).IsUnicode(false);

        builder.HasIndex(entry => new { entry.TenantId, entry.Seq }).IsUnique().HasFilter(null);
        builder.HasIndex(entry => new { entry.TenantId, entry.OccurredAtUtc });
        builder.HasIndex(entry => new { entry.TenantId, entry.EntityType, entry.EntityKey });
        // A support session's entries, for the restaurant's notice of it and the audit view grouped by session.
        builder.HasIndex(entry => new { entry.TenantId, entry.SupportSessionId, entry.Seq })
            .HasFilter("[SupportSessionId] IS NOT NULL")
            .HasDatabaseName("IX_AuditLog_SupportSession");
    }
}
