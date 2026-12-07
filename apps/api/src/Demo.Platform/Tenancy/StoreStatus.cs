namespace Demo.Platform.Tenancy;

/// <summary>Whether a store takes orders. Archiving a store is separate: an archived store is removed.</summary>
public enum StoreStatus
{
    Active,
    Inactive,
}
