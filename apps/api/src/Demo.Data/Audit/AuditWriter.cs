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
        FitsColumn(intent.Action, AuditLimits.Action, nameof(intent.Action));
        FitsColumn(intent.EntityType, AuditLimits.EntityType, nameof(intent.EntityType));
        FitsColumn(intent.EntityKey, AuditLimits.EntityKey, nameof(intent.EntityKey));
        FitsColumn(intent.Reason, AuditLimits.Reason, nameof(intent.Reason));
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

    private static void FitsColumn(string? value, int limit, string name)
    {
        if (value?.Length > limit)
        {
            throw new ArgumentException($"{name} is {value.Length} characters; the audit log keeps at most {limit}.", name);
        }
    }

    public async Task WriteAsync(AuditIntent intent, CancellationToken cancellationToken)
    {
        Record(intent);
        await db.SaveChangesAsync(cancellationToken);
    }
}
