namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     How a file compares with its indexed text.
/// </summary>
public enum OriginalFileStatus {
    Unchanged,

    /// <summary>
    ///     Modified after it was indexed.
    /// </summary>
    Changed,

    /// <summary>
    ///     Moved, deleted or out of reach.
    /// </summary>
    Missing
}
