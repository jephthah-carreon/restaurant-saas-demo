using Demo.Platform.Ordering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class PromoCodeConfiguration : IEntityTypeConfiguration<PromoCode>
{
    public void Configure(EntityTypeBuilder<PromoCode> builder)
    {
        builder.ToTable(nameof(PromoCode), Schemas.App, table =>
        {
            table.HasCheckConstraint(
                "CK_PromoCode_Discount",
                $"([Percent] IS NOT NULL AND [AmountMinor] IS NULL AND [Percent] BETWEEN 1 AND {PromoCode.MaxPercent}) OR "
                    + $"([Percent] IS NULL AND [AmountMinor] IS NOT NULL AND [AmountMinor] BETWEEN 1 AND {PromoCode.MaxAmountMinor})");
            table.HasCheckConstraint("CK_PromoCode_Limits", "[MinimumMinor] >= 1 AND [MaxUses] >= 1");
            table.HasCheckConstraint("CK_PromoCode_Dates", "[EndsOn] >= [StartsOn]");
        });

        builder.Property(code => code.Code).HasMaxLength(OrderDiscount.MaxCodeLength).IsUnicode(false);
        builder.Property(code => code.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();

        builder.HasIndex(code => new { code.TenantId, code.Code }).IsUnique().HasFilter("[ArchivedAtUtc] IS NULL");
    }
}
