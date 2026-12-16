namespace Demo.Seed;

/// <summary>Local settings for the seed. The passwords live only in the local environment, never in the repository (D7.2 (5)).</summary>
public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    /// <summary>The base domain the tenant hosts sit under: <c>{slug}.{BaseDomain}</c>.</summary>
    public string BaseDomain { get; set; } = string.Empty;

    /// <summary>The region recorded on each seeded tenant's placement.</summary>
    public string Region { get; set; } = "local";

    /// <summary>The password of the US Owner test account; without one the account is not seeded.</summary>
    public string? UsOwnerPassword { get; set; }

    /// <summary>The password of the platform admin test account; without one the account is not seeded.</summary>
    public string? PlatformAdminPassword { get; set; }
}
