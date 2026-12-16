namespace Demo.Data;

/// <summary>A save would have written a store's row outside the scope's stores. Nothing was saved.</summary>
public sealed class StoreScopeWriteException(string message) : InvalidOperationException(message);
