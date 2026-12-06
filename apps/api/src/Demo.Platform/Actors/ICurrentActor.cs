namespace Demo.Platform.Actors;

/// <summary>Who is making the current change, as written to <c>CreatedBy</c> and <c>UpdatedBy</c>.</summary>
public interface ICurrentActor
{
    /// <summary>The acting membership or platform user, or <see langword="null"/> for system work.</summary>
    Guid? Id { get; }
}
