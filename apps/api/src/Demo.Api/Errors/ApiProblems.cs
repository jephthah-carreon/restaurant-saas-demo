using Demo.Platform.Errors;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Demo.Api.Errors;

/// <summary>
/// The one way endpoints and middleware answer with a problem: each takes a catalogued error, so an uncatalogued code
/// can't be written (an architecture test keeps <c>TypedResults.Problem</c> here).
/// </summary>
internal static class ApiProblems
{
    public static ProblemHttpResult For(
        ErrorDefinition error, string? detail = null, IEnumerable<KeyValuePair<string, object?>>? extensions = null)
    {
        var all = new Dictionary<string, object?> { ["code"] = error.Code };
        foreach (var (key, value) in extensions ?? [])
        {
            all[key] = value;
        }

        return TypedResults.Problem(statusCode: error.Status, title: error.Title, detail: detail, extensions: all);
    }
}
