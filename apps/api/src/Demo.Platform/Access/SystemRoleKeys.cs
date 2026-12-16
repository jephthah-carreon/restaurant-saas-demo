namespace Demo.Platform.Access;

/// <summary>The keys of the roles the platform creates in every tenant (<see cref="Role.SystemKey"/>).</summary>
public static class SystemRoleKeys
{
    /// <summary>The tenant's Owner, who alone changes its security settings.</summary>
    public const string Owner = "owner";
}
