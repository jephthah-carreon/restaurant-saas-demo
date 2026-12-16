using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class TenantSettingsConfiguration : IEntityTypeConfiguration<TenantSettings>
{
    public void Configure(EntityTypeBuilder<TenantSettings> builder)
    {
        builder.ToTable(nameof(TenantSettings), Schemas.App);

        builder.HasIndex(settings => settings.TenantId).IsUnique();
        builder.Property(settings => settings.RequireStaffMfa).HasDefaultValue(false);
    }
}
