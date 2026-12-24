namespace Demo.Platform.Audit;

/// <summary>
/// A row that is written with the record it belongs to and hardly ever changed. Added along with
/// a change to that record, it makes no audit entry of its own: the record's entry stands for it. Added alone, changed or
/// deleted, it is still audited.
/// </summary>
public interface IWrittenOnce;
