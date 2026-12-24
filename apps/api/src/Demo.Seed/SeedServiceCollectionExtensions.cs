using Demo.Data;
using Demo.Data.Identity;
using Demo.Features.DemoRestaurants;
using Demo.Platform.Identity;

namespace Demo.Seed;

public static class SeedServiceCollectionExtensions
{
    /// <summary>The seed and the account stores it writes with. Call after the data services are registered.</summary>
    public static IServiceCollection AddDemoSeed(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SeedOptions>(configuration.GetSection(SeedOptions.SectionName));
        services.AddIdentityCore<User>().AddEntityFrameworkStores<DemoDbContext>().AddUserStore<DemoUserStore>();
        services.AddIdentityCore<PlatformUser>().AddUserStore<PlatformUserStore>();
        services.AddScoped<DemoRestaurantSetup>();
        services.AddTransient<DemoSeeder>();
        return services;
    }
}
