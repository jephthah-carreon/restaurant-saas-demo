using Demo.Platform.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class InviteConfiguration : IEntityTypeConfiguration<Invite>
{
    public void Configure(EntityTypeBuilder<Invite> builder)
    {
        builder.ToTable(nameof(Invite), Schemas.App);

        builder.Property(invite => invite.Email).HasMaxLength(Invite.MaxEmailLength);
        builder.Property(invite => invite.NormalizedEmail).HasMaxLength(Invite.MaxEmailLength);
        builder.Property(invite => invite.TokenHash).HasMaxLength(32).IsFixedLength();

        builder.HasIndex(invite => new { invite.TenantId, invite.TokenHash }).IsUnique();
        // One open invite per email; a new one revokes an expired one first.
        builder.HasIndex(invite => new { invite.TenantId, invite.NormalizedEmail })
            .IsUnique()
            .HasFilter("[AcceptedAtUtc] IS NULL AND [RevokedAtUtc] IS NULL")
            .HasDatabaseName("IX_Invite_Open");
        builder.HasIndex(invite => new { invite.TenantId, invite.MembershipId });
        builder.HasOne<Membership>().WithMany()
            .HasForeignKey(invite => new { invite.TenantId, invite.MembershipId })
            .HasPrincipalKey(membership => new { membership.TenantId, membership.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
