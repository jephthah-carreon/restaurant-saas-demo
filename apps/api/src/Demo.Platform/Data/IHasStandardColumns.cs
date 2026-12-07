namespace Demo.Platform.Data;

/// <summary>
/// An editable table's standard columns: when and by whom a row was created and last changed, and its row version.
/// The data layer fills them in on save.
/// </summary>
public interface IHasStandardColumns
{
    DateTime CreatedAtUtc { get; }

    Guid? CreatedBy { get; }

    DateTime UpdatedAtUtc { get; }

    Guid? UpdatedBy { get; }

    byte[] RowVersion { get; }
}
