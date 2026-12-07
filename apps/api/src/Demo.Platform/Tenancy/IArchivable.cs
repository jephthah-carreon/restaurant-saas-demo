namespace Demo.Platform.Tenancy;

/// <summary>A row that is archived rather than deleted. Queries hide archived rows unless they ask for them.</summary>
public interface IArchivable
{
    DateTime? ArchivedAtUtc { get; }
}
