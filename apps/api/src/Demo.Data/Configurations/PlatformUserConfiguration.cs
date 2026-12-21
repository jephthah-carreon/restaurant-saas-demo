using Demo.Platform.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

/// <summary>Platform staff accounts and their tokens and passkeys, shaped like Identity's own user tables.</summary>
internal sealed class PlatformUserConfiguration :
    IEntityTypeConfiguration<PlatformUser>,
    IEntityTypeConfiguration<PlatformUserToken>,
    IEntityTypeConfiguration<PlatformUserPasskey>
{
    private const int IdentityNameLength = 256;
    private const int TokenKeyLength = 128;
    private const int CredentialIdLength = 1024;

    public void Configure(EntityTypeBuilder<PlatformUser> builder)
    {
        builder.ToTable(nameof(PlatformUser), Schemas.Platform);
        builder.HasKey(user => user.Id);
        builder.Property(user => user.UserName).HasMaxLength(IdentityNameLength);
        builder.Property(user => user.NormalizedUserName).HasMaxLength(IdentityNameLength);
        builder.Property(user => user.Email).HasMaxLength(IdentityNameLength);
        builder.Property(user => user.NormalizedEmail).HasMaxLength(IdentityNameLength);
        builder.Property(user => user.ConcurrencyStamp).IsConcurrencyToken();
        builder.Ignore(user => user.IsSuspended);
        builder.Property(user => user.DisplayName).HasMaxLength(PlatformUser.MaxDisplayNameLength);
        builder.HasIndex(user => user.NormalizedUserName).IsUnique();
        builder.HasIndex(user => user.NormalizedEmail).IsUnique();
        builder.HasMany<PlatformUserToken>().WithOne().HasForeignKey(token => token.UserId).IsRequired();
        builder.HasMany<PlatformUserPasskey>().WithOne().HasForeignKey(passkey => passkey.UserId).IsRequired();
    }

    // Identity's token and passkey classes are mapped for tenant accounts; these must not join that hierarchy.
    public void Configure(EntityTypeBuilder<PlatformUserToken> builder)
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable(nameof(PlatformUserToken), Schemas.Platform);
        builder.HasKey(token => new { token.UserId, token.LoginProvider, token.Name });
        builder.Property(token => token.LoginProvider).HasMaxLength(TokenKeyLength);
        builder.Property(token => token.Name).HasMaxLength(TokenKeyLength);
    }

    public void Configure(EntityTypeBuilder<PlatformUserPasskey> builder)
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable(nameof(PlatformUserPasskey), Schemas.Platform);
        builder.HasKey(passkey => passkey.CredentialId);
        builder.Property(passkey => passkey.CredentialId).HasMaxLength(CredentialIdLength);
        builder.OwnsOne(passkey => passkey.Data).ToJson();
    }
}
