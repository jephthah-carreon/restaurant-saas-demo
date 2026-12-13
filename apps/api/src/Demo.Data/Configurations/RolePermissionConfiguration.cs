using Demo.Platform.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable(nameof(RolePermission), Schemas.App);

        builder.HasKey(permission => new { permission.TenantId, permission.RoleId, permission.PermissionKey });
        builder.Property(permission => permission.PermissionKey).HasMaxLength(64).IsUnicode(false);
        builder.HasOne<Role>().WithMany()
            .HasForeignKey(permission => new { permission.TenantId, permission.RoleId })
            .HasPrincipalKey(role => new { role.TenantId, role.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
