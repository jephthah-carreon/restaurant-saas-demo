namespace Demo.Api.Auth;

internal static class NeverCachedExtensions
{
    /// <summary>Marks responses that carry secrets or one-time challenges as not to be stored by any cache.</summary>
    public static TBuilder NeverCached<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
}
