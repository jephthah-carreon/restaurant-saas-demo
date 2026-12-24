using Demo.Platform.Access;
using Demo.Platform.Ordering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class OrderDiscountConfiguration : IEntityTypeConfiguration<OrderDiscount>
{
    public void Configure(EntityTypeBuilder<OrderDiscount> builder)
    {
        builder.ToTable(nameof(OrderDiscount), Schemas.App, table =>
        {
            table.HasCheckConstraint("CK_OrderDiscount_AmountMinor", "[AmountMinor] >= 0");
            table.HasCheckConstraint(
                "CK_OrderDiscount_Kind",
                "([Kind] = 'PromoCode' AND [Code] IS NOT NULL) OR ([Kind] = 'Comp' AND [Reason] IS NOT NULL AND [MembershipId] IS NOT NULL)");
        });

        builder.Property(discount => discount.Code).HasMaxLength(OrderDiscount.MaxCodeLength);
        builder.Property(discount => discount.Reason).HasMaxLength(OrderDiscount.MaxReasonLength);
        builder.BelongsTo<OrderDiscount, PromoCode>(nameof(OrderDiscount.PromoCodeId));
        builder.BelongsTo<OrderDiscount, Membership>(nameof(OrderDiscount.MembershipId));
    }
}
