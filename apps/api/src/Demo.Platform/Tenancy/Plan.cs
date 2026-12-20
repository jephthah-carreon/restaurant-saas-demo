namespace Demo.Platform.Tenancy;

/// <summary>What a tenant pays for: how many stores, people and devices it may have. Plans change through migrations only.</summary>
public sealed class Plan
{
    public required string Key { get; init; }

    public required string Name { get; init; }

    /// <summary>Where the plan comes in a list, smallest first.</summary>
    public int SortOrder { get; init; }

    /// <summary>How many active stores a tenant may have.</summary>
    public int MaxStores { get; init; }

    /// <summary>How many members a tenant may have, open invites included.</summary>
    public int MaxStaff { get; init; }

    /// <summary>How many devices a tenant may have.</summary>
    public int MaxDevices { get; init; }
}

/// <summary>The plans' keys.</summary>
public static class PlanKeys
{
    public const string Starter = "starter";
    public const string Standard = "standard";
    public const string Business = "business";
}
