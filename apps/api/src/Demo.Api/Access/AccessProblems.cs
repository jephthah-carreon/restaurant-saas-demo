using Demo.Platform.Errors;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Demo.Api.Access;

/// <summary>The problems an access check answers with, one shape each whichever check refuses the request.</summary>
internal static class AccessProblems
{
    public static ProblemHttpResult PermissionDenied(string detail, string? permission = null)
    {
        var error = ErrorCatalogue.PermissionDenied;
        var extensions = new Dictionary<string, object?> { ["code"] = error.Code };
        if (permission is not null)
        {
            extensions["permission"] = permission;
        }

        return TypedResults.Problem(statusCode: error.Status, title: error.Title, detail: detail, extensions: extensions);
    }

    public static ProblemHttpResult AllStoresRequired()
    {
        var error = ErrorCatalogue.AllStoresRequired;
        return TypedResults.Problem(
            statusCode: error.Status,
            title: error.Title,
            detail: "This changes the whole restaurant, so it needs access to every store.",
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });
    }
}
