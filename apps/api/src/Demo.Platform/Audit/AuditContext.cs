namespace Demo.Platform.Audit;

/// <summary>
/// Who is acting and from where, for every audit entry the scope writes (D5.3, D1.2l). Immutable, set once by whatever
/// starts the scope: the request pipeline, a job or a webhook.
/// </summary>
public interface IAuditContext
{
    ActorType ActorType { get; }

    /// <summary>The membership for staff, the platform user, the device; <see langword="null"/> for system and anonymous actors.</summary>
    Guid? ActorId { get; }

    /// <summary>The actor's name at the time, kept even after they are renamed or removed.</summary>
    string ActorName { get; }

    /// <summary>The account behind a staff member, when there is one.</summary>
    Guid? UserId { get; }

    Guid? SupportSessionId { get; }

    /// <summary>The demo persona session behind the request (D7.2 (1)), which tells visitors sharing a persona apart.</summary>
    Guid? DemoSessionId { get; }

    string? IpAddress { get; }

    string? UserAgent { get; }

    /// <summary>Ties the field changes and the business-intent entries of one request together.</summary>
    string? TraceId { get; }
}

/// <inheritdoc cref="IAuditContext"/>
public sealed record AuditContext(
    ActorType ActorType,
    Guid? ActorId,
    string ActorName,
    Guid? UserId = null,
    Guid? SupportSessionId = null,
    string? IpAddress = null,
    string? UserAgent = null,
    string? TraceId = null,
    Guid? DemoSessionId = null) : IAuditContext
{
    /// <summary>Work no person started, named for the job or process doing it.</summary>
    public static AuditContext System(string name, string? traceId = null) => new(ActorType.System, null, name, TraceId: traceId);
}

/// <summary>The scope's audit context. Without one, a save that needs an audit entry fails (fail closed, D5.3).</summary>
public sealed class AuditContextHolder
{
    public IAuditContext? Current { get; private set; }

    /// <exception cref="InvalidOperationException">The scope's audit context is already set.</exception>
    public void Use(AuditContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Current is not null)
        {
            throw new InvalidOperationException("This scope's audit context is already set; it can't change mid-scope.");
        }

        Current = context;
    }
}
