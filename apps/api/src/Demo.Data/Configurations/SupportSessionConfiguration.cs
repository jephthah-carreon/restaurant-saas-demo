using Demo.Platform.Identity;
using Demo.Platform.Support;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class SupportSessionConfiguration : IEntityTypeConfiguration<SupportSession>
{
    public void Configure(EntityTypeBuilder<SupportSession> builder)
    {
        builder.ToTable(nameof(SupportSession), Schemas.Platform);

        builder.Property(session => session.Reason).HasMaxLength(SupportSession.MaxReasonLength);
        builder.Property(session => session.AdminName).HasMaxLength(PlatformUser.MaxDisplayNameLength);
        builder.Property(session => session.HandoffCodeHash).HasMaxLength(32).IsFixedLength();
        // Two people ending a session at once: the second save finds it already ended.
        builder.Property(session => session.EndedAtUtc).IsConcurrencyToken();
        // Two "allow changes" at once: only the first is recorded.
        builder.Property(session => session.ChangesAllowedAtUtc).IsConcurrencyToken();

        builder.HasIndex(session => session.PlatformUserId)
            .IsUnique()
            .HasFilter("[EndedAtUtc] IS NULL")
            .HasDatabaseName("IX_SupportSession_OpenPerAdmin");
        builder.HasIndex(session => new { session.TenantId, session.StartedAtUtc });
        builder.HasIndex(session => session.HandoffCodeHash)
            .IsUnique()
            .HasFilter("[HandoffCodeHash] IS NOT NULL")
            .HasDatabaseName("IX_SupportSession_HandoffCode");
        // A temporary demo admin's sessions go with them; the tenant's audit log keeps the record.
        builder.HasOne<PlatformUser>().WithMany().HasForeignKey(session => session.PlatformUserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(session => session.TenantId).OnDelete(DeleteBehavior.NoAction);
    }
}
