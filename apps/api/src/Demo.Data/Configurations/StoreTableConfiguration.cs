using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class StoreTableConfiguration : IEntityTypeConfiguration<StoreTable>
{
    public void Configure(EntityTypeBuilder<StoreTable> builder)
    {
        builder.ToTable(nameof(StoreTable), Schemas.App);

        builder.Property(table => table.Name).HasMaxLength(StoreTable.MaxNameLength);

        builder.HasIndex(table => new { table.TenantId, table.StoreId, table.Name }).IsUnique().HasFilter("[ArchivedAtUtc] IS NULL");
        builder.HasOne<Store>().WithMany()
            .HasForeignKey(table => new { table.TenantId, table.StoreId })
            .HasPrincipalKey(store => new { store.TenantId, store.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
