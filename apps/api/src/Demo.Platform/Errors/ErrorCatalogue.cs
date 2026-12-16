namespace Demo.Platform.Errors;

/// <summary>Every error code the API can report.</summary>
public static class ErrorCatalogue
{
    /// <summary>The request body is not JSON the endpoint accepts.</summary>
    public static ErrorDefinition MalformedJson { get; } =
        new("request.malformed_json", "The request body is not valid JSON for this endpoint.", 400);

    /// <summary>The caller's role lacks the permission the endpoint needs; the problem names it (D8.3 (2)).</summary>
    public static ErrorDefinition PermissionDenied { get; } = new("permission.denied", "Permission denied", 403);
}
