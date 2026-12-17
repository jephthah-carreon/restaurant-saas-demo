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

    /// <summary>
    /// A request that started anonymous and has just signed someone in: from here on its entries name that person. Only an
    /// anonymous actor can be replaced: a scope that knows who is acting changes hands only by signing them out first.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="context"/> is anonymous.</exception>
    /// <exception cref="InvalidOperationException">The scope has no audit context, or its actor is already identified.</exception>
    public void SignedIn(AuditContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.ActorType == ActorType.Anonymous)
        {
            throw new ArgumentException("Signing in needs the actor who signed in, not an anonymous one.", nameof(context));
        }

        if (Current is null)
        {
            throw new InvalidOperationException("This scope has no audit context to sign in from.");
        }

        if (Current.ActorType != ActorType.Anonymous)
        {
            throw new InvalidOperationException("This scope's actor is already identified; signing in can't replace them.");
        }

        Current = context;
    }

    /// <summary>The request has ended its actor's session: from here on it acts anonymously, from the same place.</summary>
    /// <exception cref="InvalidOperationException">The scope's actor isn't a signed-in person.</exception>
    public void SignedOut()
    {
        if (Current is not AuditContext
            {
                ActorType: ActorType.PlatformStaff or ActorType.StaffMember or ActorType.Customer,
            } current)
        {
            throw new InvalidOperationException("Only a signed-in person can sign out.");
        }

        Current = current with
        {
            ActorType = ActorType.Anonymous,
            ActorId = null,
            ActorName = "Anonymous",
            UserId = null,
            SupportSessionId = null,
            DemoSessionId = null,
        };
    }
}
