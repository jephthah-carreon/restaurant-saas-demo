using Demo.Platform.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable(nameof(Role), Schemas.App);

        builder.Property(role => role.Name).HasMaxLength(100);
        builder.Property(role => role.SystemKey).HasMaxLength(32).IsUnicode(false);
        builder.HasIndex(role => new { role.TenantId, role.SystemKey }).IsUnique();
    }
}
