using System.ComponentModel.DataAnnotations;

namespace Demo.Api.RateLimiting;

/// <summary>Settings from the <c>RateLimits</c> section (D21.2). Defaults are the demo profile's starting values.</summary>
public sealed class RateLimitOptions
{
    public const string SectionName = "RateLimits";

    /// <summary>Requests per minute from one client address, across the whole API.</summary>
    [Range(1, int.MaxValue)]
    public int PerIpPerMinute { get; set; } = 300;

    /// <summary>Payment messages per minute from one address, which count apart: a provider sends every restaurant's from a few.</summary>
    [Range(1, int.MaxValue)]
    public int WebhooksPerIpPerMinute { get; set; } = 3000;

    /// <summary>Attempts per minute at each real sign-in step from one client address; Identity lockout guards the account.</summary>
    [Range(1, int.MaxValue)]
    public int SignInPerIpPerMinute { get; set; } = 10;

    /// <summary>Demo persona sign-ins per minute from one client address.</summary>
    [Range(1, int.MaxValue)]
    public int DemoSignInPerIpPerMinute { get; set; } = 10;

    /// <summary>Demo persona sign-ins per hour from one client address.</summary>
    [Range(1, int.MaxValue)]
    public int DemoSignInPerIpPerHour { get; set; } = 30;

    /// <summary>Temporary demo admin identities per hour from one client address.</summary>
    [Range(1, int.MaxValue)]
    public int DemoAdminPerIpPerHour { get; set; } = 3;

    /// <summary>Restaurants of their own that visitors make in a day from one client address.</summary>
    [Range(1, int.MaxValue)]
    public int VisitorRestaurantsPerIpPerDay { get; set; } = 1;

    /// <summary>Files uploaded per minute from one client address. Each is held in memory while it is read.</summary>
    [Range(1, int.MaxValue)]
    public int UploadsPerIpPerMinute { get; set; } = 20;

    /// <summary>Carts priced per minute for one client address.</summary>
    [Range(1, int.MaxValue)]
    public int QuotesPerIpPerMinute { get; set; } = 60;

    /// <summary>Orders placed per minute from one client address, refused ones too.</summary>
    [Range(1, int.MaxValue)]
    public int CheckoutPerIpPerMinute { get; set; } = 5;

    /// <summary>Orders placed per hour from one client address, refused ones too.</summary>
    [Range(1, int.MaxValue)]
    public int CheckoutPerIpPerHour { get; set; } = 30;

    /// <summary>Refunds given or looked at beforehand per minute from one client address.</summary>
    [Range(1, int.MaxValue)]
    public int RefundsPerIpPerMinute { get; set; } = 10;

    /// <summary>Live connections open at once from one client address: a restaurant's screens and its guests can share one.</summary>
    [Range(1, int.MaxValue)]
    public int LiveConnectionsPerIp { get; set; } = 20;

    /// <summary>Live connections open at once on this API instance; one in five is kept for staff.</summary>
    [Range(1, int.MaxValue)]
    public int LiveConnections { get; set; } = 500;
}
