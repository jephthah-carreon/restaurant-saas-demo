using Demo.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.IntegrationTests;

/// <summary>The migration tools and the migration bundle build the context through this factory, not through the hosts.</summary>
public sealed class DesignTimeDbContextFactoryTests
{
    [Fact]
    public void The_migration_tools_build_the_hosts_model_with_passkeys()
    {
        using var db = new DesignTimeDbContextFactory().CreateDbContext([]);

        db.Model.FindEntityType(typeof(IdentityUserPasskey<Guid>)).ShouldNotBeNull();
        db.Database.HasPendingModelChanges().ShouldBeFalse();
    }
}
