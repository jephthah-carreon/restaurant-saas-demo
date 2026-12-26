using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Demo.Platform.Json;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Demo.Api.OpenApi;

internal static class ApiDocuments
{
    public const string Storefront = "storefront";
    public const string Backoffice = "backoffice";
    public const string Platform = "platform";

    public const string RoutePattern = "/api/openapi/{documentName}.json";

    private static readonly Dictionary<string, string> _titles = new()
    {
        [Storefront] = "Demo Storefront API",
        [Backoffice] = "Demo Back Office API",
        [Platform] = "Demo Platform API",
    };

    public static IServiceCollection AddApiDocuments(this IServiceCollection services)
    {
        foreach (var (name, title) in _titles)
        {
            services.AddOpenApi(name, options =>
            {
                options.ShouldInclude = description =>
                    description.GroupName == name || description.GroupName == ApiGroupNames.Auth;
                options.AddSchemaTransformer(AddEnumNamesAsync);
                options.AddDocumentTransformer((document, _, _) =>
                {
                    document.Info.Title = title;
                    document.Info.Version = "v1";
                    ErrorCodes.AddTo(document);
                    return Task.CompletedTask;
                });
            });
        }

        return services;
    }

    /// <summary>
    /// Says which names an enum has, and what is in a list of them: the schema generator only knows that of the
    /// framework's own enum converter.
    /// </summary>
    private static async Task AddEnumNamesAsync(
        OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        var type = context.JsonTypeInfo;
        var underlying = Nullable.GetUnderlyingType(type.Type);
        if ((underlying ?? type.Type) is { IsEnum: true } values)
        {
            schema.Enum = [.. Enum.GetNames(values).Select(name => (JsonNode)EnumNameJsonConverter.NameOf(name))];
            if (underlying is not null)
            {
                schema.Enum.Add(null!);
            }
        }
        else if (type is { Kind: JsonTypeInfoKind.Enumerable, ElementType: { IsEnum: true } element })
        {
            schema.Items = await context.GetOrCreateSchemaAsync(element, null, cancellationToken);
        }
    }
}
