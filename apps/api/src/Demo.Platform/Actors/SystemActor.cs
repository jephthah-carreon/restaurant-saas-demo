namespace Demo.Platform.Actors;

/// <summary>The actor for work no person started: jobs, migrations and seeding.</summary>
public sealed class SystemActor : ICurrentActor
{
    public Guid? Id => null;
}
