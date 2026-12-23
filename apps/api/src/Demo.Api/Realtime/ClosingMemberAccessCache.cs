using Demo.Data.Access;
using Demo.Platform.Access;

namespace Demo.Api.Realtime;

/// <summary>
/// Whatever changes a member's access already has it forgotten here, so this also closes the connections opened with the
/// old one (D11.1 (3)). The page connects again, and what it may watch is checked anew.
/// </summary>
internal sealed class ClosingMemberAccessCache(MemberAccessCache cache, LiveConnections connections) : IMemberAccessCache
{
    public ValueTask<MemberAccess?> GetAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        cache.GetAsync(tenantId, userId, cancellationToken);

    public async ValueTask ForgetMemberAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
    {
        await cache.ForgetMemberAsync(tenantId, userId, cancellationToken);
        connections.CloseUser(tenantId, userId);
    }

    public async ValueTask ForgetTenantAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await cache.ForgetTenantAsync(tenantId, cancellationToken);
        connections.CloseStaff(tenantId);
    }
}
