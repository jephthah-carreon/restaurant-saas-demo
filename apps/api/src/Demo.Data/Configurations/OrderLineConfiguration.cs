using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    public void Configure(EntityTypeBuilder<OrderLine> builder)
    {
        builder.ToTable(nameof(OrderLine), Schemas.App, table =>
        {
            table.HasCheckConstraint("CK_OrderLine_Quantity", "[Quantity] >= 1");
            table.HasCheckConstraint("CK_OrderLine_TotalMinor", "[UnitPriceMinor] >= 0 AND [TotalMinor] = [UnitPriceMinor] * [Quantity]");
            table.HasCheckConstraint("CK_OrderLine_DiscountMinor", "[DiscountMinor] BETWEEN 0 AND [TotalMinor]");
            table.HasCheckConstraint(
                "CK_OrderLine_ParentLineId",
                "([Kind] = 'ComboPart' AND [ParentLineId] IS NOT NULL) OR ([Kind] <> 'ComboPart' AND [ParentLineId] IS NULL)");
            table.HasCheckConstraint("CK_OrderLine_MenuItemId", "[MenuItemId] IS NOT NULL OR [Kind] NOT IN ('Item', 'ComboPart')");
            table.HasCheckConstraint("CK_OrderLine_SurchargePercent", "[SurchargePercent] IS NULL OR ([Kind] = 'Surcharge' AND [SurchargePercent] > 0)");
        });

        builder.Property(line => line.Name).HasMaxLength(OrderLine.MaxNameLength);
        builder.Property(line => line.SurchargePercent).HasPrecision(5, 2);
        // Also what the sales figures need of a line.
        builder.HasIndex(line => new { line.TenantId, line.OrderId, line.ParentLineId })
            .IncludeProperties(line => new { line.Kind, line.MenuItemId, line.Quantity, line.TotalMinor, line.DiscountMinor })
            .IsCreatedOnline();
        builder.BelongsToInOrder<OrderLine, OrderLine>(nameof(OrderLine.ParentLineId));
        builder.BelongsTo<OrderLine, MenuItem>(nameof(OrderLine.MenuItemId));
        builder.Has(line => line.Options, nameof(OrderLineOption.OrderLineId));
        builder.HasInOrder(line => line.Taxes, nameof(OrderLineTax.OrderLineId));
    }
}

internal sealed class OrderLineOptionConfiguration : IEntityTypeConfiguration<OrderLineOption>
{
    public void Configure(EntityTypeBuilder<OrderLineOption> builder)
    {
        builder.ToTable(nameof(OrderLineOption), Schemas.App, table =>
            table.HasCheckConstraint("CK_OrderLineOption_PriceMinor", "[PriceMinor] >= 0"));

        builder.Property(option => option.Name).HasMaxLength(OrderLine.MaxNameLength);
        builder.BelongsTo<OrderLineOption, ModifierOption>(nameof(OrderLineOption.ModifierOptionId));
    }
}
