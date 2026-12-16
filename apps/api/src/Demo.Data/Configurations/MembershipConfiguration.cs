using Demo.Platform.Access;
using Demo.Platform.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class MembershipConfiguration : IEntityTypeConfiguration<Membership>
{
    public void Configure(EntityTypeBuilder<Membership> builder)
    {
        builder.ToTable(nameof(Membership), Schemas.App);

        builder.Property(membership => membership.DisplayName).HasMaxLength(200);
        builder.Property(membership => membership.DemoPersonaKey).HasMaxLength(Membership.MaxDemoPersonaKeyLength).IsUnicode(false);
        builder.HasIndex(membership => new { membership.TenantId, membership.DemoPersonaKey }).IsUnique()
            .HasFilter($"[{nameof(Membership.DemoPersonaKey)}] IS NOT NULL");

        // Archived rows count too: adding a removed person back restores their row, so they keep one history.
        builder.HasIndex(membership => new { membership.TenantId, membership.UserId }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(membership => membership.UserId).OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(membership => new { membership.TenantId, membership.RoleId });
        builder.HasOne<Role>().WithMany()
            .HasForeignKey(membership => new { membership.TenantId, membership.RoleId })
            .HasPrincipalKey(role => new { role.TenantId, role.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
