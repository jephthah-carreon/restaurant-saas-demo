using Demo.Platform.Audit;
using Demo.Platform.Tenancy;

namespace Demo.Api.PlatformUsers;

/// <summary>
/// Runs platform staff's writes to tenant and identity rows on the tenant login, in a scope of their own: with the
/// tenant set for a tenant's rows, so row-level security and the tenant's audit chain apply as for a support session
/// (D6.5 (4)), or with none for identity rows. The platform login itself still writes only platform tables and named
/// procedures (D6.5 (3)).
/// </summary>
internal sealed class TenantLoginScopes(IServiceScopeFactory scopes, AuditContextHolder audit)
{
    public async Task<T> RunAsync<T>(Guid? tenantId, Func<IServiceProvider, Task<T>> work)
    {
        if (audit.Current is not AuditContext { ActorType: ActorType.PlatformStaff } actor)
        {
            throw new InvalidOperationException("Only platform staff run work in a tenant-login scope.");
        }

        await using var scope = scopes.CreateAsyncScope();
        if (tenantId is { } id)
        {
            scope.ServiceProvider.GetRequiredService<TenantContext>().Use(id);
        }

        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(actor);
        return await work(scope.ServiceProvider);
    }
}
