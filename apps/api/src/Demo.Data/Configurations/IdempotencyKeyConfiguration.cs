using System.Security.Cryptography;
using Demo.Platform.Idempotency;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class IdempotencyKeyConfiguration : IEntityTypeConfiguration<IdempotencyKey>
{
    public void Configure(EntityTypeBuilder<IdempotencyKey> builder)
    {
        builder.ToTable(nameof(IdempotencyKey), Schemas.Operations);

        builder.HasKey(key => new { key.TenantId, key.Key });
        builder.Property(key => key.Key).ValueGeneratedNever();
        builder.Property(key => key.RequestHash).HasMaxLength(SHA256.HashSizeInBytes).IsFixedLength();
    }
}
