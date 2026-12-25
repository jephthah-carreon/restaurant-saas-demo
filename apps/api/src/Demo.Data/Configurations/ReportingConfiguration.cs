using Demo.Platform.Ordering;
using Demo.Platform.Reporting;
using Demo.Platform.Taxes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

/// <summary>The views the reports' figures come from. Row-level security limits them through the tables they read.</summary>
internal sealed class SalesEntryConfiguration : IEntityTypeConfiguration<SalesEntry>
{
    public void Configure(EntityTypeBuilder<SalesEntry> builder)
    {
        builder.ToView(nameof(SalesEntry), Schemas.Reporting).HasNoKey();
        builder.Property(entry => entry.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();
    }
}

internal sealed class ProductEntryConfiguration : IEntityTypeConfiguration<ProductEntry>
{
    public void Configure(EntityTypeBuilder<ProductEntry> builder)
    {
        builder.ToView(nameof(ProductEntry), Schemas.Reporting).HasNoKey();
        builder.Property(entry => entry.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();
    }
}

internal sealed class TaxEntryConfiguration : IEntityTypeConfiguration<TaxEntry>
{
    public void Configure(EntityTypeBuilder<TaxEntry> builder)
    {
        builder.ToView(nameof(TaxEntry), Schemas.Reporting).HasNoKey();
        builder.Property(entry => entry.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();
        builder.Property(entry => entry.Code).HasMaxLength(TaxComponent.MaxCodeLength).IsUnicode(false);
        builder.Property(entry => entry.Name).HasMaxLength(TaxComponent.MaxNameLength);
        builder.Property(entry => entry.Rate).HasPrecision(7, 6);
    }
}

internal sealed class RefundEntryConfiguration : IEntityTypeConfiguration<RefundEntry>
{
    public void Configure(EntityTypeBuilder<RefundEntry> builder)
    {
        builder.ToView(nameof(RefundEntry), Schemas.Reporting).HasNoKey();
        builder.Property(entry => entry.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();
    }
}

internal sealed class DiscountEntryConfiguration : IEntityTypeConfiguration<DiscountEntry>
{
    public void Configure(EntityTypeBuilder<DiscountEntry> builder)
    {
        builder.ToView(nameof(DiscountEntry), Schemas.Reporting).HasNoKey();
        builder.Property(entry => entry.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();
        builder.Property(entry => entry.Code).HasMaxLength(OrderDiscount.MaxCodeLength);
    }
}
