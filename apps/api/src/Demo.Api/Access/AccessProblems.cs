using Demo.Api.Errors;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Demo.Api.Access;

/// <summary>The problems an access check answers with, one shape each whichever check refuses the request.</summary>
internal static class AccessProblems
{
    public static ProblemHttpResult PermissionDenied(string detail, string? permission = null) => ApiProblems.For(
        ErrorCatalogue.PermissionDenied,
        detail,
        permission is null ? null : [new("permission", permission)]);

    public static ProblemHttpResult AllStoresRequired() => ApiProblems.For(
        ErrorCatalogue.AllStoresRequired, "This changes the whole restaurant, so it needs access to every store.");

    public static ProblemHttpResult SupportReadOnly() => ApiProblems.For(
        ErrorCatalogue.SupportReadOnly, "A support session can look but not change anything. This attempt is in the restaurant's audit log.");
}
