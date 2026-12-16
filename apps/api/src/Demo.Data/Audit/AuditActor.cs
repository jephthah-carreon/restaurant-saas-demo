using Demo.Platform.Actors;
using Demo.Platform.Audit;

namespace Demo.Data.Audit;

/// <summary>The actor stamped on <c>CreatedBy</c> and <c>UpdatedBy</c>: the audit context's, so both name the same person.</summary>
public sealed class AuditActor(AuditContextHolder audit) : ICurrentActor
{
    public Guid? Id => audit.Current?.ActorId;
}
