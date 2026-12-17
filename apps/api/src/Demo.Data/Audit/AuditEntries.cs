using Demo.Platform.Audit;

namespace Demo.Data.Audit;

/// <summary>Builds audit rows from the scope's audit context, for row changes and business-intent entries alike.</summary>
internal static class AuditEntries
{
    public static IAuditContext Require(AuditContextHolder audit, string what) => audit.Current
        ?? throw new AuditContextMissingException($"{what} needs an audit context, and none is set for this scope.");

    public static AuditLogEntry Create(
        IAuditContext actor,
        Guid? tenantId,
        DateTime occurredAtUtc,
        string action,
        string? entityType,
        string? entityKey,
        string? changes,
        string? reason = null) => new()
        {
            Id = SequentialIds.New(),
            TenantId = tenantId,
            OccurredAtUtc = occurredAtUtc,
            ActorType = actor.ActorType,
            ActorId = actor.ActorId,
            ActorName = actor.ActorName,
            UserId = actor.UserId,
            SupportSessionId = actor.SupportSessionId,
            DemoSessionId = actor.DemoSessionId,
            IpAddress = actor.IpAddress,
            UserAgent = actor.UserAgent,
            TraceId = actor.TraceId,
            Action = action,
            EntityType = entityType,
            EntityKey = entityKey,
            Changes = changes,
            Reason = reason,
        };
}
