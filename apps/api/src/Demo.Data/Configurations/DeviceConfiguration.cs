using Demo.Platform.Devices;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> builder)
    {
        builder.ToTable(nameof(Device), Schemas.App);

        builder.Property(device => device.Name).HasMaxLength(Device.MaxNameLength);
        builder.Property(device => device.ReaderId).HasMaxLength(Device.MaxReaderIdLength).IsUnicode(false);
        builder.Property(device => device.PairingCodeHash).HasMaxLength(32).IsFixedLength();

        builder.HasIndex(device => new { device.TenantId, device.StoreId });
        builder.HasIndex(device => new { device.TenantId, device.PairingCodeHash })
            .IsUnique()
            .HasFilter("[PairingCodeHash] IS NOT NULL")
            .HasDatabaseName("IX_Device_PairingCode");
        builder.HasOne<Store>().WithMany()
            .HasForeignKey(device => new { device.TenantId, device.StoreId })
            .HasPrincipalKey(store => new { store.TenantId, store.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
