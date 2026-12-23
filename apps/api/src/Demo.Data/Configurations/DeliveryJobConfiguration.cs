using Demo.Platform.Ordering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class DeliveryJobConfiguration : IEntityTypeConfiguration<DeliveryJob>
{
    public void Configure(EntityTypeBuilder<DeliveryJob> builder)
    {
        builder.ToTable(nameof(DeliveryJob), Schemas.App, table =>
            table.HasCheckConstraint("CK_DeliveryJob_Fees", "[QuotedFeeMinor] >= 0 AND [ActualFeeMinor] >= 0"));

        builder.Property(job => job.ExternalId).HasMaxLength(DeliveryJob.MaxExternalIdLength).IsUnicode(false);
        builder.Property(job => job.TrackingUrl).HasMaxLength(DeliveryJob.MaxTrackingUrlLength);
        builder.Property(job => job.CourierName).HasMaxLength(Customer.MaxNameLength);
        builder.Property(job => job.CourierPhone).HasMaxLength(Customer.MaxPhoneLength);
    }
}
