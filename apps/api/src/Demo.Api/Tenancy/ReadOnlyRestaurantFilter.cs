using Demo.Api.Errors;
using Demo.Platform.Errors;

namespace Demo.Api.Tenancy;

/// <summary>Endpoint metadata: it changes nothing in the restaurant, though its method says it might.</summary>
internal sealed record ChangesNothing;

/// <summary>In the back office of a read-only restaurant, refuses whatever could change it, for every role.</summary>
internal sealed class ReadOnlyRestaurantFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        return HostResolutionMiddleware.IsReadOnly(http)
            && !HttpMethods.IsGet(http.Request.Method)
            && http.GetEndpoint()?.Metadata.GetMetadata<ChangesNothing>() is null
            ? ApiProblems.For(ErrorCatalogue.RestaurantReadOnly, "This restaurant is here to be looked at. Nobody can change it.")
            : await next(context);
    }
}
