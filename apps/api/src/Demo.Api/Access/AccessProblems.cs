using Demo.Platform.Errors;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Demo.Api.Access;

/// <summary>The one shape of a <c>permission.denied</c> problem, whichever check refuses the request.</summary>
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
}
