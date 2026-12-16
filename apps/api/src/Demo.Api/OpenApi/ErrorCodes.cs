using System.Text.Json.Nodes;
using Demo.Platform.Errors;
using Microsoft.OpenApi;

namespace Demo.Api.OpenApi;

/// <summary>
/// Exports the error catalogue (D5.8) into each OpenAPI document as the <c>ErrorCode</c> schema, so the generated
/// frontend client types every code a problem can carry.
/// </summary>
internal static class ErrorCodes
{
    public const string SchemaName = "ErrorCode";

    public static void AddTo(OpenApiDocument document)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        document.Components.Schemas[SchemaName] = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Description = "The code in a problem's `code` field (D5.8). The general request.* and server.* codes can come with other"
                + " statuses of the same kind than the one listed:\n\n"
                + string.Join("\n", ErrorCatalogue.All.Select(error => $"- `{error.Code}` ({error.Status}): {error.Title}")),
            Enum = [.. ErrorCatalogue.All.Select(error => (JsonNode)JsonValue.Create(error.Code))],
        };
    }
}
