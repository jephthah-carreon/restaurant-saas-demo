using Demo.Platform.Access;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class MembershipStoreConfiguration : IEntityTypeConfiguration<MembershipStore>
{
    public void Configure(EntityTypeBuilder<MembershipStore> builder)
    {
        builder.ToTable(nameof(MembershipStore), Schemas.App);

        builder.HasKey(link => new { link.TenantId, link.MembershipId, link.StoreId });
        builder.HasOne<Membership>().WithMany()
            .HasForeignKey(link => new { link.TenantId, link.MembershipId })
            .HasPrincipalKey(membership => new { membership.TenantId, membership.Id })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(link => new { link.TenantId, link.StoreId });
        builder.HasOne<Store>().WithMany()
            .HasForeignKey(link => new { link.TenantId, link.StoreId })
            .HasPrincipalKey(store => new { store.TenantId, store.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
