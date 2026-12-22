using Demo.Platform.Menus;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class ModifierGroupConfiguration : IEntityTypeConfiguration<ModifierGroup>
{
    public void Configure(EntityTypeBuilder<ModifierGroup> builder)
    {
        builder.ToTable(nameof(ModifierGroup), Schemas.App, table =>
        {
            table.HasCheckConstraint("CK_ModifierGroup_MinSelections", "[MinSelections] >= 0");
            table.HasCheckConstraint("CK_ModifierGroup_MaxSelections", "[MaxSelections] >= 1 AND [MaxSelections] >= [MinSelections]");
            table.HasCheckConstraint("CK_ModifierGroup_FreeSelections", "[FreeSelections] >= 0");
        });

        builder.Property(group => group.Name).HasMaxLength(ModifierGroup.MaxNameLength);
        builder.Property(group => group.KitchenName).HasMaxLength(ModifierGroup.MaxNameLength);
    }
}
