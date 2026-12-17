using System.ComponentModel.DataAnnotations;

namespace Demo.Api.Configuration;

/// <summary>Settings from the <c>App</c> configuration section.</summary>
public sealed class AppOptions
{
    public const string SectionName = "App";

    /// <summary>The base domain the app hosts sit under, such as <c>demo.localhost</c>.</summary>
    [Required]
    public string BaseDomain { get; set; } = string.Empty;

    /// <summary>The region new tenants are placed in, recorded on their placement row.</summary>
    public string Region { get; set; } = "local";

    /// <summary>The CIDR range of the reverse proxy whose forwarded headers are trusted; none when empty.</summary>
    public string? TrustedProxyNetwork { get; set; }
}
