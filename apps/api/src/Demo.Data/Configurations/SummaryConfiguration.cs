using Demo.Platform.Reporting;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class SalesDayConfiguration : IEntityTypeConfiguration<SalesDay>
{
    public void Configure(EntityTypeBuilder<SalesDay> builder)
    {
        builder.ToTable(nameof(SalesDay), Schemas.Reporting);
        builder.HasKey(row => new { row.TenantId, row.StoreId, row.BusinessDate, row.Source, row.Type, row.Currency });
        builder.Property(row => row.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();
        builder.BelongsTo<SalesDay, Store>(nameof(SalesDay.StoreId));
    }
}

internal sealed class SalesHourConfiguration : IEntityTypeConfiguration<SalesHour>
{
    public void Configure(EntityTypeBuilder<SalesHour> builder)
    {
        builder.ToTable(nameof(SalesHour), Schemas.Reporting);
        builder.HasKey(row => new { row.TenantId, row.StoreId, row.BusinessDate, row.LocalHour, row.Currency });
        builder.Property(row => row.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();
        builder.BelongsTo<SalesHour, Store>(nameof(SalesHour.StoreId));
    }
}

internal sealed class ProductDayConfiguration : IEntityTypeConfiguration<ProductDay>
{
    public void Configure(EntityTypeBuilder<ProductDay> builder)
    {
        builder.ToTable(nameof(ProductDay), Schemas.Reporting);
        builder.HasKey(row => new { row.TenantId, row.StoreId, row.BusinessDate, row.MenuItemId, row.SoldAsId, row.Currency });
        builder.Property(row => row.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();
        builder.BelongsTo<ProductDay, Store>(nameof(ProductDay.StoreId));
    }
}

internal sealed class TaxDayConfiguration : IEntityTypeConfiguration<TaxDay>
{
    public void Configure(EntityTypeBuilder<TaxDay> builder)
    {
        builder.ToTable(nameof(TaxDay), Schemas.Reporting);
        builder.HasKey(row => new { row.TenantId, row.StoreId, row.BusinessDate, row.Code, row.Rate, row.Currency });
        builder.Property(row => row.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();
        builder.Property(row => row.Code).HasMaxLength(TaxComponent.MaxCodeLength).IsUnicode(false);
        builder.Property(row => row.Name).HasMaxLength(TaxComponent.MaxNameLength);
        builder.Property(row => row.Rate).HasPrecision(7, 6);
        builder.BelongsTo<TaxDay, Store>(nameof(TaxDay.StoreId));
    }
}

internal sealed class SummaryProgressConfiguration : IEntityTypeConfiguration<SummaryProgress>
{
    public void Configure(EntityTypeBuilder<SummaryProgress> builder)
    {
        builder.ToTable(nameof(SummaryProgress), Schemas.Reporting, table =>
            table.HasCheckConstraint("CK_SummaryProgress_One", $"[Id] = {SummaryProgress.OnlyId}"));
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.Watermark).HasMaxLength(8).IsFixedLength();
    }
}
