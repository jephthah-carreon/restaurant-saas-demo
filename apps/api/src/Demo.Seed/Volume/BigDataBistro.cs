namespace Demo.Seed.Volume;

/// <summary>What every database knows the large restaurant by.</summary>
public static class BigDataBistro
{
    public const string Slug = "big-data-bistro";
    public const string Name = "Big Data Bistro";

    /// <summary>Fixed, so the catalog still knows the restaurant after its database is made again.</summary>
    public static readonly Guid TenantId = new("019c0000-0000-7000-8000-00000000b16d");
}
