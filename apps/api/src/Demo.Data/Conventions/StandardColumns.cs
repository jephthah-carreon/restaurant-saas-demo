using Demo.Platform.Data;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data.Conventions;

internal static class StandardColumns
{
    public static void Apply(ModelBuilder modelBuilder)
    {
        var editable = modelBuilder.Model.GetEntityTypes()
            .Where(entityType => typeof(IHasStandardColumns).IsAssignableFrom(entityType.ClrType))
            .ToList();

        foreach (var entityType in editable)
        {
            modelBuilder.Entity(entityType.ClrType).Property(nameof(IHasStandardColumns.RowVersion)).IsRowVersion();
        }
    }
}
