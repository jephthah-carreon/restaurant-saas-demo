namespace Demo.Api.Auth;

/// <summary>Links in account emails, to a tenant's own host.</summary>
internal static class AccountLinks
{
    /// <summary>The back office page on the host, with the token in the fragment, so it never reaches a server log.</summary>
    public static string For(string host, string page, string token) => $"https://{host}/manage/{page}#token={token}";

    /// <summary>The host the request came to: the raw header's ASCII name without a port, as tenant resolution reads it.</summary>
    public static string RequestHost(HttpContext context) =>
        new HostString(context.Request.Headers.Host.ToString()).Host.ToLowerInvariant();
}
