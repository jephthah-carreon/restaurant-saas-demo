using System.Security.Cryptography;
using Demo.Platform.Access;
using Demo.Platform.Devices;
using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable(nameof(Order), Schemas.App, table =>
        {
            table.HasCheckConstraint("CK_Order_Number", "[Number] >= 1");
            table.HasCheckConstraint("CK_Order_LocalHour", "[LocalHour] BETWEEN 0 AND 23");
            table.HasCheckConstraint(
                "CK_Order_Total",
                "[TotalMinor] = [SubtotalMinor] + [ChargesMinor] - [DiscountMinor] + [TipMinor] + CASE WHEN [PricesIncludeTax] = 1 THEN 0 ELSE [TaxMinor] END");
            table.HasCheckConstraint(
                "CK_Order_Amounts", "[SubtotalMinor] >= 0 AND [ChargesMinor] >= 0 AND [TaxMinor] >= 0 AND [TipMinor] >= 0 AND [TotalMinor] >= 0");
            table.HasCheckConstraint("CK_Order_DiscountMinor", "[DiscountMinor] BETWEEN 0 AND [SubtotalMinor] + [ChargesMinor]");
            table.HasCheckConstraint("CK_Order_RefundedMinor", "[RefundedMinor] BETWEEN 0 AND [TotalMinor]");
            table.HasCheckConstraint("CK_Order_TableNumber", "[TableNumber] IS NULL OR [Type] = 'DineIn'");
            table.HasCheckConstraint("CK_Order_PickupAtUtc", "[PickupAtUtc] IS NULL OR [Type] = 'Pickup'");
            table.HasCheckConstraint("CK_Order_Address", "[Type] <> 'Delivery' OR [AddressLine1] IS NOT NULL OR [DetailsErasedAtUtc] IS NOT NULL");
            table.HasCheckConstraint(
                "CK_Order_External", "([ExternalSource] IS NULL AND [ExternalId] IS NULL) OR ([ExternalSource] IS NOT NULL AND [ExternalId] IS NOT NULL)");
        });

        builder.Property(order => order.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();
        builder.Property(order => order.ExternalSource).HasMaxLength(32).IsUnicode(false);
        builder.Property(order => order.ExternalId).HasMaxLength(Order.MaxExternalIdLength).IsUnicode(false);
        builder.Property(order => order.CustomerName).HasMaxLength(Customer.MaxNameLength);
        builder.Property(order => order.CustomerEmail).HasMaxLength(Customer.MaxEmailLength);
        builder.Property(order => order.CustomerPhone).HasMaxLength(Customer.MaxPhoneLength);
        builder.Property(order => order.TableNumber).HasMaxLength(Order.MaxTableNumberLength);
        builder.Property(order => order.AddressLine1).HasMaxLength(Order.MaxAddressLineLength);
        builder.Property(order => order.AddressLine2).HasMaxLength(Order.MaxAddressLineLength);
        builder.Property(order => order.AddressCity).HasMaxLength(Order.MaxCityLength);
        builder.Property(order => order.AddressRegion).HasMaxLength(Order.MaxRegionLength);
        builder.Property(order => order.AddressPostalCode).HasMaxLength(Order.MaxPostalCodeLength);
        builder.Property(order => order.AddressLatitude).HasPrecision(9, 6);
        builder.Property(order => order.AddressLongitude).HasPrecision(9, 6);
        builder.Property(order => order.TrackingTokenHash).HasMaxLength(SHA256.HashSizeInBytes).IsFixedLength();
        builder.Property(order => order.EmailTokenHash).HasMaxLength(SHA256.HashSizeInBytes).IsFixedLength();
        builder.Property(order => order.ReceiptTitle).HasMaxLength(TaxProfile.MaxReceiptTitleLength);
        builder.Property(order => order.TaxIdLabel).HasMaxLength(TaxProfile.MaxTaxIdLabelLength);
        builder.Property(order => order.TaxId).HasMaxLength(TaxProfile.MaxTaxIdLength);
        builder.Property(order => order.Instructions).HasMaxLength(Order.MaxInstructionsLength);

        // Holds all that the sales figures need of an order, so a store's trading days are read from this index alone.
        builder.HasIndex(order => new { order.TenantId, order.StoreId, order.BusinessDate, order.Number }).IsUnique()
            .IncludeProperties(order => new
            {
                order.LocalHour,
                order.Source,
                order.Type,
                order.Currency,
                order.PricesIncludeTax,
                order.Status,
                order.PaymentStatus,
                order.TaxMinor,
                order.TipMinor,
            })
            .IsCreatedOnline();
        builder.HasIndex(order => new { order.TenantId, order.ExternalSource, order.ExternalId }).IsUnique()
            .HasFilter("[ExternalId] IS NOT NULL");
        builder.HasIndex(order => new { order.TenantId, order.StoreId, order.Status });
        builder.HasIndex(order => new { order.TenantId, order.StoreId, order.PickupAtUtc }).HasFilter("[PickupAtUtc] IS NOT NULL");
        builder.HasIndex(order => new { order.TenantId, order.TrackingTokenHash }).IsUnique().HasFilter("[TrackingTokenHash] IS NOT NULL");
        builder.HasIndex(order => new { order.TenantId, order.EmailTokenHash }).IsUnique().HasFilter("[EmailTokenHash] IS NOT NULL");
        builder.HasIndex(order => new { order.TenantId, order.CheckoutKey }).IsUnique().HasFilter("[CheckoutKey] IS NOT NULL");
        // Which orders still have details to empty.
        builder.HasIndex(order => new { order.TenantId, order.PlacedAtUtc }).HasFilter("[DetailsErasedAtUtc] IS NULL").IncludeProperties(order => order.Status)
            .IsCreatedOnline();
        // The summaries of the reports ask what changed since their last run.
        builder.HasIndex(order => order.RowVersion).IncludeProperties(order => new { order.TenantId, order.StoreId, order.BusinessDate }).IsCreatedOnline();
        builder.BelongsTo<Order, Store>(nameof(Order.StoreId));
        builder.BelongsTo<Order, Menu>(nameof(Order.MenuId));
        builder.BelongsTo<Order, Customer>(nameof(Order.CustomerId));
        builder.BelongsTo<Order, Membership>(nameof(Order.CreatedByMembershipId));
        builder.BelongsTo<Order, Device>(nameof(Order.DeviceId));
        builder.Has(order => order.Lines, nameof(OrderLine.OrderId));
        builder.Has(order => order.Taxes, nameof(OrderTax.OrderId));
        builder.Has(order => order.Discounts, nameof(OrderDiscount.OrderId));
        builder.Has(order => order.History, nameof(OrderStatusChange.OrderId));
        builder.Has(order => order.Payments, nameof(Payment.OrderId));
        builder.Has(order => order.Refunds, nameof(Refund.OrderId));
        builder.Has(order => order.DeliveryJobs, nameof(DeliveryJob.OrderId));
    }
}
