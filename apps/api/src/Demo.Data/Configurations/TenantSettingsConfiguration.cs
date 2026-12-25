using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class TenantSettingsConfiguration : IEntityTypeConfiguration<TenantSettings>
{
    public void Configure(EntityTypeBuilder<TenantSettings> builder)
    {
        builder.ToTable(nameof(TenantSettings), Schemas.App, table => table.HasCheckConstraint(
            "CK_TenantSettings_KeepOrderDetailsDays",
            $"[KeepOrderDetailsDays] BETWEEN {TenantSettings.MinKeepOrderDetailsDays} AND {TenantSettings.MaxKeepOrderDetailsDays}"));

        builder.HasIndex(settings => settings.TenantId).IsUnique();
        builder.Property(settings => settings.RequireStaffMfa).HasDefaultValue(false);
    }
}
