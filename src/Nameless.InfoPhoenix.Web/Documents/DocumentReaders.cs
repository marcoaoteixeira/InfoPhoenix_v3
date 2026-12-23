namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     Chooses the reader of a document by its file extension.
/// </summary>
public sealed class DocumentReaders(IEnumerable<IDocumentReader> readers) {
    /// <summary>
    ///     The reader for the file, or <see langword="null" /> when its extension is not supported. Does not
    ///     touch the disk.
    /// </summary>
    public IDocumentReader? Find(string path) {
        var extension = Path.GetExtension(path);

        return readers.FirstOrDefault(reader => string.Equals(reader.Extension, extension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Frees what the readers keep open between files.
    /// </summary>
    public void Close() {
        foreach (var reader in readers) {
            reader.Close();
        }
    }
}