using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Net.Http.Headers;

namespace Demo.Api.Security;

/// <summary>
/// Refuses a write unless the browser says it came from this origin (<c>Sec-Fetch-Site</c>, or <c>Origin</c> where a
/// browser sends no fetch metadata) and it carries the signed-in user's antiforgery token. A request with neither header
/// is refused: every caller is a browser app, and webhooks opt out.
/// </summary>
internal sealed partial class CsrfDefencesMiddleware(RequestDelegate next, ILogger<CsrfDefencesMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, IAntiforgery antiforgery)
    {
        var request = context.Request;
        // Routing answers a wrong method or content type (405, 415) with an endpoint of its own, which runs no app code.
        if (IsSafe(request.Method)
            || context.GetEndpoint() is not RouteEndpoint endpoint
            || endpoint.Metadata.GetMetadata<CsrfDefencesDisabled>() is not null)
        {
            await next(context);
            return;
        }

        if (OriginRefusal(request) is { } reason)
        {
            LogRefused(logger, request.Method, request.Path, reason);
            await RefuseAsync(context, CsrfDefences.OriginRefusedCode, "This request didn't come from this site.");
            return;
        }

        if (!await antiforgery.IsRequestValidAsync(context))
        {
            LogRefused(logger, request.Method, request.Path, "antiforgery token missing or invalid");
            CsrfDefences.ClearToken(context);
            await RefuseAsync(context, CsrfDefences.TokenInvalidCode, "The security token is missing or out of date. Try again.");
            return;
        }

        await next(context);
    }

    private static bool IsSafe(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method);

    private static string? OriginRefusal(HttpRequest request)
    {
        var fetchSite = request.Headers["Sec-Fetch-Site"].ToString();
        if (fetchSite.Length > 0)
        {
            return fetchSite == "same-origin" ? null : $"Sec-Fetch-Site is {fetchSite}";
        }

        var origin = request.Headers[HeaderNames.Origin].ToString();
        if (origin.Length > 0)
        {
            return string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase)
                ? null
                : "Origin is another site";
        }

        return "neither Sec-Fetch-Site nor Origin was sent";
    }

    private static Task RefuseAsync(HttpContext context, string code, string detail) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Request refused",
            detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = code })
        .ExecuteAsync(context);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refused {Method} {Path}: {Reason}")]
    private static partial void LogRefused(ILogger logger, string method, PathString path, string reason);
}
