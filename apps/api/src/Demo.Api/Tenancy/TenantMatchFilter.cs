using Demo.Platform.Tenancy;

namespace Demo.Api.Tenancy;

/// <summary>
/// Answers 404 to a signed-in user whose session belongs to another tenant than the host's, as if the endpoint weren't
/// there. Anonymous requests pass; the endpoint decides what they may see.
/// </summary>
internal sealed class TenantMatchFilter(ITenantContext tenant) : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var user = context.HttpContext.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            return next(context);
        }

        var hostTenant = tenant.TenantId
            ?? throw new InvalidOperationException("No tenant is set: the endpoint's group must require a tenant host.");

        return Guid.TryParse(user.FindFirst(TenantClaimTypes.TenantId)?.Value, out var userTenant) && userTenant == hostTenant
            ? next(context)
            : ValueTask.FromResult<object?>(TypedResults.NotFound());
    }
}
