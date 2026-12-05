namespace Demo.Platform.Errors;

/// <summary>Every error code the API can report.</summary>
public static class ErrorCatalogue
{
    /// <summary>The request body is not JSON the endpoint accepts.</summary>
    public static ErrorDefinition MalformedJson { get; } =
        new("request.malformed_json", "The request body is not valid JSON for this endpoint.", 400);
}
