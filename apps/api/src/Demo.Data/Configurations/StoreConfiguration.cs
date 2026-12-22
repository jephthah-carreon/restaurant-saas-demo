using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        builder.ToTable(nameof(Store), Schemas.App, table =>
        {
            table.HasCheckConstraint("CK_Store_CloseoutHour", $"[CloseoutHour] BETWEEN 0 AND {Store.MaxCloseoutHour}");
            table.HasCheckConstraint(
                "CK_Store_PreviousTradingDay",
                "([PreviousTimeZone] IS NULL AND [PreviousCloseoutHour] IS NULL AND [TradingDayChangesOn] IS NULL)"
                + " OR ([PreviousTimeZone] IS NOT NULL AND [PreviousCloseoutHour] IS NOT NULL AND [TradingDayChangesOn] IS NOT NULL)");
        });

        builder.Property(store => store.Slug).HasMaxLength(63).IsUnicode(false);
        builder.HasIndex(store => new { store.TenantId, store.Slug }).IsUnique();
        builder.Property(store => store.Name).HasMaxLength(200);
        builder.Property(store => store.TimeZone).HasMaxLength(64).IsUnicode(false);
        builder.Property(store => store.PreviousTimeZone).HasMaxLength(64).IsUnicode(false);
    }
}
