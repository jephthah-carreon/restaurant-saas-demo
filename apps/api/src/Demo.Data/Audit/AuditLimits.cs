namespace Demo.Data.Audit;

/// <summary>Column lengths of the audit log that callers fill, shared by the table and the writer's checks.</summary>
internal static class AuditLimits
{
    public const int Action = 100;
    public const int EntityType = 100;
    public const int EntityKey = 200;
    public const int Reason = 500;
}
