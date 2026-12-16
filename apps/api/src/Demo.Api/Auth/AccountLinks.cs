namespace Demo.Api.Auth;

/// <summary>Links in account emails, back to the host the request came to.</summary>
internal static class AccountLinks
{
    /// <summary>
    /// The page on this host with the token in the fragment, so it never reaches a server log. The host is the raw
    /// header's ASCII name without a port, as tenant resolution reads it.
    /// </summary>
    public static string For(HttpContext context, string page, string token)
    {
        var host = new HostString(context.Request.Headers.Host.ToString()).Host.ToLowerInvariant();
        return $"https://{host}/{page}#token={token}";
    }
}
