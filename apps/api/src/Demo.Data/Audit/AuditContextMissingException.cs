namespace Demo.Data.Audit;

/// <summary>A save needed an audit entry and the scope has no audit context, so nothing was saved (fail closed, D5.3).</summary>
public sealed class AuditContextMissingException(string message) : InvalidOperationException(message);
