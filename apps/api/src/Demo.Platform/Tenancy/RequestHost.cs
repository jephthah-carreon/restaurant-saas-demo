namespace Demo.Platform.Tenancy;

/// <summary>A request's host name, normalised, and what it serves.</summary>
/// <param name="Kind">What the host serves.</param>
/// <param name="Name">The host in lower case, without a port or a trailing dot; empty when the request named none.</param>
public sealed record RequestHost(HostKind Kind, string Name)
{
    public const string PlatformLabel = "admin";

    /// <summary>Classifies a host name (as <c>HostString.Host</c> gives it, without the port) against the base domain.</summary>
    public static RequestHost Classify(string? host, string baseDomain)
    {
        var name = Normalize(host);
        var domain = Normalize(baseDomain);

        if (name == domain)
        {
            return new RequestHost(HostKind.Landing, name);
        }

        return name == $"{PlatformLabel}.{domain}"
            ? new RequestHost(HostKind.Platform, name)
            : new RequestHost(HostKind.Tenant, name);
    }

    /// <summary>Lower-cases a host name and removes a trailing dot.</summary>
    public static string Normalize(string? host) => (host ?? string.Empty).TrimEnd('.').ToLowerInvariant();
}
