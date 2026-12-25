using Demo.Data;
using Demo.Data.Identity;
using Demo.Features.DemoRestaurants;
using Demo.Platform.Identity;
using Demo.Seed.Volume;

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
        services.AddOptions<VolumeOptions>().Bind(configuration.GetSection(VolumeOptions.SectionName))
            .Validate(volume => volume is { Orders: >= 0, Days: >= 1 }, "The large restaurant needs zero or more orders and at least one day.");
        services.AddTransient<OrderVolumeSeeder>();
        services.AddTransient<VolumeRegistration>();
        return services;
    }
}
