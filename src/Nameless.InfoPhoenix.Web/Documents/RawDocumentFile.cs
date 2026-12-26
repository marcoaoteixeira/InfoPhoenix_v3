namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     The stored copy of the file of a document.
/// </summary>
public sealed class RawDocumentFile {
    public Guid DocumentId { get; set; }

    /// <summary>
    ///     When the file that was copied was last modified (UTC).
    /// </summary>
    public DateTimeOffset FileModifiedAt { get; set; }

    /// <summary>
    ///     The file, compressed with GZip. Keep it the last property, and so the last column: SQLite reads through the
    ///     content to reach a column after it.
    /// </summary>
    public required byte[] Content { get; set; }
}
