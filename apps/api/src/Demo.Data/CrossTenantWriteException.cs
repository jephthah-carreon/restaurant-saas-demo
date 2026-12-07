namespace Demo.Data;

/// <summary>A save would have written a row outside the scope's tenant. Nothing was saved.</summary>
public sealed class CrossTenantWriteException(string message) : InvalidOperationException(message);
