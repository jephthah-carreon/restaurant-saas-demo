namespace Demo.Platform.Errors;

/// <summary>An error the API reports to clients, identified by a stable code.</summary>
/// <param name="Code">The stable, dot-separated error code clients branch on.</param>
/// <param name="Title">A short, human-readable summary of the error.</param>
/// <param name="Status">The HTTP status code the error is reported with.</param>
public sealed record ErrorDefinition(string Code, string Title, int Status);
