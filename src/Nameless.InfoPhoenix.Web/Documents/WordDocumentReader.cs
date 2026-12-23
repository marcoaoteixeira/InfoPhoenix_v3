namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     Reads the types of document that need Microsoft Word: one reader for each extension, all with the same Word.
/// </summary>
public sealed class WordDocumentReader(string extension, WordApplication word) : IDocumentReader {
    public string Extension => extension;

    public Task<string> ReadAsync(string path, CancellationToken ct = default) {
        return Task.FromResult(word.Read(path));
    }

    public void Close() {
        word.Close();
    }
}
