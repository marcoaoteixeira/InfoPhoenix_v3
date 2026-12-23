namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     Returns the text of one type of document.
/// </summary>
public interface IDocumentReader {
    /// <summary>
    ///     The supported file extension, with the dot: ".txt".
    /// </summary>
    string Extension { get; }

    /// <summary>
    ///     Reads the text of the document. Throws when the file cannot be read.
    /// </summary>
    Task<string> ReadAsync(string path, CancellationToken ct = default);

    /// <summary>
    ///     Called at the end of each indexing run, to free what the reader keeps open between files. Must not throw.
    /// </summary>
    void Close() {
    }
}