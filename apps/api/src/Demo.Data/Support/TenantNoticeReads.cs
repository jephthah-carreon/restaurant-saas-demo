using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data.Support;

/// <summary>
/// Marks the restaurant's notices read, on the tenant login, which may change only when a notice was read; row-level
/// security keeps it to the host's own tenant. Not audited: dismissing a notice changes nothing the notice reports.
/// </summary>
public sealed class TenantNoticeReads(DemoDbContext db, ITenantContext tenant, TimeProvider timeProvider)
{
    /// <summary><see langword="false"/> when the notice isn't this restaurant's.</summary>
    public async Task<bool> MarkReadAsync(Guid noticeId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var tenantId = tenant.TenantId ?? throw new InvalidOperationException("Notices are read on a restaurant's host.");
        var matched = await db.TenantNotices
            .Where(notice => notice.Id == noticeId && notice.TenantId == tenantId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(notice => notice.ReadAtUtc, notice => notice.ReadAtUtc ?? now), cancellationToken);
        return matched == 1;
    }
}
