using Demo.Platform.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class PasswordResetConfiguration : IEntityTypeConfiguration<PasswordReset>
{
    public void Configure(EntityTypeBuilder<PasswordReset> builder)
    {
        builder.ToTable(nameof(PasswordReset), Schemas.Operations);

        builder.Property(reset => reset.Id).ValueGeneratedNever();
        builder.Property(reset => reset.TokenHash).HasMaxLength(32).IsFixedLength();

        builder.HasIndex(reset => new { reset.TenantId, reset.TokenHash }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(reset => reset.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
