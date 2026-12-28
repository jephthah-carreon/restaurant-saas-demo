using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Demo.Api.Errors;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace Demo.Api.RateLimiting;

/// <summary>
/// In-memory rate limits keyed by client address (D21.2): a coarse limit on every request, and tighter ones that some
/// endpoints opt into. A refused request gets 429, <c>Retry-After</c> and <c>request.rate_limited</c>.
/// </summary>
internal static class RateLimits
{
    public const string AppWide = "app-wide";
    public const string SignIn = "sign-in";
    public const string DemoSignIn = "demo-sign-in";
    public const string DemoAdmin = "demo-admin";
    public const string Uploads = "uploads";
    public const string Quotes = "quotes";
    public const string Checkout = "checkout";
    public const string VisitorRestaurants = "visitor-restaurants";
    public const string Refunds = "refunds";
    public const string LiveConnections = "live-connections";

    private static readonly TimeSpan _minute = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _hour = TimeSpan.FromHours(1);

    public static IServiceCollection AddRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RateLimitOptions>()
            .Bind(configuration.GetSection(RateLimitOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<RateLimitRejections>();

        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>((limiter, settings) =>
        {
            var limits = settings.Value;
            limiter.GlobalLimiter = new MarkingLimiter(PartitionedRateLimiter.Create<HttpContext, string>(context =>
                context.GetEndpoint()?.Metadata.GetMetadata<WebhookMetadata>() is null
                    ? RateLimitPartition.GetFixedWindowLimiter(ClientAddress(context), _ => Window(limits.PerIpPerMinute, _minute))
                    : RateLimitPartition.GetFixedWindowLimiter($"webhooks|{ClientAddress(context)}", _ => Window(limits.WebhooksPerIpPerMinute, _minute))));
            limiter.AddPolicy(SignIn, context => RateLimitPartition.GetFixedWindowLimiter(
                $"{ClientAddress(context)}|{(context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText}", _ => Window(limits.SignInPerIpPerMinute, _minute)));
            limiter.AddPolicy(DemoSignIn, context => RateLimitPartition.Get(ClientAddress(context), _ => new OwnedChainedLimiter(
                new FixedWindowRateLimiter(Window(limits.DemoSignInPerIpPerMinute, _minute)),
                new FixedWindowRateLimiter(Window(limits.DemoSignInPerIpPerHour, _hour)))));
            limiter.AddPolicy(DemoAdmin, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress(context), _ => Window(limits.DemoAdminPerIpPerHour, _hour)));
            limiter.AddPolicy(Uploads, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress(context), _ => Window(limits.UploadsPerIpPerMinute, _minute)));
            limiter.AddPolicy(Quotes, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress(context), _ => Window(limits.QuotesPerIpPerMinute, _minute)));
            limiter.AddPolicy(Checkout, context => RateLimitPartition.Get(ClientAddress(context), _ => new OwnedChainedLimiter(
                new FixedWindowRateLimiter(Window(limits.CheckoutPerIpPerMinute, _minute)),
                new FixedWindowRateLimiter(Window(limits.CheckoutPerIpPerHour, _hour)))));
            limiter.AddPolicy(Refunds, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress(context), _ => Window(limits.RefundsPerIpPerMinute, _minute)));
            // A connection holds its permit for as long as it is open: its request ends with it. Staff have their own places
            // next to the guests on the restaurant's network.
            limiter.AddPolicy(LiveConnections, context => RateLimitPartition.GetConcurrencyLimiter(
                (ClientAddress(context), context.GetEndpoint()?.Metadata.GetMetadata<HubMetadata>()?.HubType), _ => new() { PermitLimit = limits.LiveConnectionsPerIp, QueueLimit = 0 }));
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = RejectAsync;
        });

        return services.AddRateLimiter(_ => { });
    }

    /// <summary>Counts an endpoint's requests as a provider's messages and not as a visitor's requests.</summary>
    public static RouteHandlerBuilder WithWebhookRateLimit(this RouteHandlerBuilder endpoint) => endpoint.WithMetadata(new WebhookMetadata());

    /// <summary>Applies a tighter policy and documents its 429.</summary>
    public static RouteHandlerBuilder WithRateLimit(this RouteHandlerBuilder endpoint, string policy) =>
        endpoint.RequireRateLimiting(policy).ProducesProblem(StatusCodes.Status429TooManyRequests);

    private static FixedWindowRateLimiterOptions Window(int permits, TimeSpan window) =>
        new() { PermitLimit = permits, Window = window, QueueLimit = 0, AutoReplenishment = true };

    /// <summary>
    /// Whom a request counts against. Behind the trusted proxy this is the visitor's address (UseForwardedHeaders runs
    /// first). One IPv6 connection usually has a whole /64 to pick addresses from, so those count as one.
    /// </summary>
    public static string ClientAddress(HttpContext context)
    {
        if (context.Connection.RemoteIpAddress is not { } address)
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? $"{new IPAddress([.. address.GetAddressBytes().AsSpan(0, 8), .. new byte[8]])}/64"
            : address.ToString();
    }

    private sealed class WebhookMetadata;

    private static async ValueTask RejectAsync(OnRejectedContext rejected, CancellationToken cancellationToken)
    {
        var context = rejected.HttpContext;
        var policy = MarkingLimiter.Refused(context) ? null : context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
        context.RequestServices.GetRequiredService<RateLimitRejections>().Add(policy ?? AppWide);
        // A limit on what is open at once doesn't know when a place comes free.
        var wait = rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter) ? retryAfter : TimeSpan.FromSeconds(30);
        context.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

        await ApiProblems.For(ErrorCatalogue.RateLimited, "Too many requests from this address. Try again after the time in Retry-After.")
            .ExecuteAsync(context);
    }
}
