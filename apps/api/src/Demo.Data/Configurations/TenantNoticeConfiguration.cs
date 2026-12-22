using Demo.Platform.Identity;
using Demo.Platform.Support;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class TenantNoticeConfiguration : IEntityTypeConfiguration<TenantNotice>
{
    public void Configure(EntityTypeBuilder<TenantNotice> builder)
    {
        builder.ToTable(nameof(TenantNotice), Schemas.Platform);

        builder.Property(notice => notice.Kind).HasMaxLength(32).IsUnicode(false);
        builder.Property(notice => notice.AdminName).HasMaxLength(PlatformUser.MaxDisplayNameLength);
        builder.Property(notice => notice.Reason).HasMaxLength(SupportSession.MaxReasonLength);

        builder.HasIndex(notice => new { notice.TenantId, notice.CreatedAtUtc });
        // No key to the session: a temporary demo admin's sessions are deleted with them, and the notice stays.
        builder.HasOne<Tenant>().WithMany().HasForeignKey(notice => notice.TenantId).OnDelete(DeleteBehavior.NoAction);
    }
}
