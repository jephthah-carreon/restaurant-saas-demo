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
}
