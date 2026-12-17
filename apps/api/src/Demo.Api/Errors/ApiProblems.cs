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

    /// <summary>A validation problem naming each field that failed and why.</summary>
    public static ValidationProblem Validation(IDictionary<string, string[]> errors) => TypedResults.ValidationProblem(
        errors,
        title: ErrorCatalogue.ValidationFailed.Title,
        extensions: new Dictionary<string, object?> { ["code"] = ErrorCatalogue.ValidationFailed.Code });

    /// <summary>A validation problem for checks the request model can't express, such as the password rules.</summary>
    public static ValidationProblem Validation(string field, IEnumerable<string> errors) => TypedResults.ValidationProblem(
        new Dictionary<string, string[]> { [field] = [.. errors] },
        title: ErrorCatalogue.ValidationFailed.Title,
        extensions: new Dictionary<string, object?> { ["code"] = ErrorCatalogue.ValidationFailed.Code });
}
