using System.Text.Json;
using Demo.Platform.Audit;
using Demo.Platform.Tenancy;

namespace Demo.Data.Audit;

/// <inheritdoc cref="IAuditWriter"/>
internal sealed class AuditWriter(DemoDbContext db, AuditContextHolder audit, ITenantContext tenant, TimeProvider timeProvider)
    : IAuditWriter
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public void Record(AuditIntent intent)
    {
        ArgumentNullException.ThrowIfNull(intent);
        ArgumentException.ThrowIfNullOrWhiteSpace(intent.Action);
        var actor = AuditEntries.Require(audit, $"Writing {intent.Action}");
        db.AuditLog.Add(AuditEntries.Create(
            actor,
            tenant.TenantId,
            timeProvider.GetUtcNow().UtcDateTime,
            intent.Action,
            intent.EntityType,
            intent.EntityKey,
            intent.Details is null ? null : JsonSerializer.Serialize(intent.Details, _json),
            intent.Reason));
    }

    public async Task WriteAsync(AuditIntent intent, CancellationToken cancellationToken)
    {
        Record(intent);
        await db.SaveChangesAsync(cancellationToken);
    }
}
