namespace Demo.Platform.Access;

/// <summary>A row that belongs to one store: a store-scoped member sees and changes it only in their stores (D6.4).</summary>
public interface IStoreOwned
{
    Guid StoreId { get; }
}
