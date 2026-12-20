using Demo.Platform.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class JobRunConfiguration : IEntityTypeConfiguration<JobRun>
{
    public void Configure(EntityTypeBuilder<JobRun> builder)
    {
        builder.ToTable(nameof(JobRun), Schemas.Operations);

        builder.Property(run => run.Id).ValueGeneratedNever();
        builder.Property(run => run.Job).HasMaxLength(JobRun.MaxJobLength).IsUnicode(false);
        builder.Property(run => run.Error).HasMaxLength(JobRun.MaxErrorLength);

        builder.HasIndex(run => new { run.Job, run.StartedAtUtc });
        builder.HasIndex(run => run.StartedAtUtc)
            .HasFilter("[Status] IN ('Failed', 'Stopped')")
            .HasDatabaseName("IX_JobRun_Problems");
    }
}
