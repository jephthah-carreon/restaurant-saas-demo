using Demo.Platform.Taxes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class TaxComponentConfiguration : IEntityTypeConfiguration<TaxComponent>
{
    public void Configure(EntityTypeBuilder<TaxComponent> builder)
    {
        builder.ToTable(nameof(TaxComponent), Schemas.App, table =>
        {
            table.HasCheckConstraint("CK_TaxComponent_Rate", "[Rate] BETWEEN 0 AND 1");
            table.HasCheckConstraint("CK_TaxComponent_EffectiveUntil", "[EffectiveUntil] > [EffectiveFrom]");
        });

        builder.Property(component => component.Code).HasMaxLength(TaxComponent.MaxCodeLength).IsUnicode(false);
        builder.Property(component => component.Name).HasMaxLength(TaxComponent.MaxNameLength);
        builder.Property(component => component.Rate).HasPrecision(7, 6);
        builder.Property(component => component.SourceUrl).HasMaxLength(TaxComponent.MaxSourceUrlLength);
        builder.PrimitiveCollection(component => component.AppliesTo).ElementType(kind => kind.HasConversion<string>());
        builder.HasIndex(component => new { component.TenantId, component.StoreId, component.Code, component.EffectiveFrom }).IsUnique();
        builder.HasOne<TaxProfile>().WithMany()
            .HasForeignKey(component => new { component.TenantId, component.StoreId })
            .HasPrincipalKey(profile => new { profile.TenantId, profile.StoreId })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
