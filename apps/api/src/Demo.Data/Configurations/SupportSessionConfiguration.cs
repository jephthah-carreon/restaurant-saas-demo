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
        // Two people ending a session at once: the second save finds it already ended.
        builder.Property(session => session.EndedAtUtc).IsConcurrencyToken();

        builder.HasIndex(session => session.PlatformUserId)
            .IsUnique()
            .HasFilter("[EndedAtUtc] IS NULL")
            .HasDatabaseName("IX_SupportSession_OpenPerAdmin");
        builder.HasIndex(session => new { session.TenantId, session.StartedAtUtc });
        // A temporary demo admin's sessions go with them; the tenant's audit log keeps the record.
        builder.HasOne<PlatformUser>().WithMany().HasForeignKey(session => session.PlatformUserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(session => session.TenantId).OnDelete(DeleteBehavior.NoAction);
    }
}
