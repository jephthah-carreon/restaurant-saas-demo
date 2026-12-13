using Demo.Platform.Access;
using Demo.Platform.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable(nameof(UserSession), Schemas.Operations);

        builder.Property(session => session.Device).HasMaxLength(UserSession.MaxDeviceLength);

        builder.HasIndex(session => new { session.TenantId, session.MembershipId });
        builder.HasOne<Membership>().WithMany()
            .HasForeignKey(session => new { session.TenantId, session.MembershipId })
            .HasPrincipalKey(membership => new { membership.TenantId, membership.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
