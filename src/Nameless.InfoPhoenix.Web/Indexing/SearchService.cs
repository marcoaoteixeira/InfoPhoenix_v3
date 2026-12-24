using Nameless.InfoPhoenix.Web.Documents;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     A document found, with the name of its collection.
/// </summary>
public sealed record SearchResult(Guid DocumentId, string FileName, string CollectionName, IReadOnlyList<SnippetPart> Snippet);

/// <summary>
///     An indexed document: its file and its whole text, with the words searched apart.
/// </summary>
public sealed record IndexedDocument(DocumentFile File, IReadOnlyList<SnippetPart> Text);

/// <summary>
///     Searches the documents of all collections.
/// </summary>
public sealed class SearchService(DocumentIndex index, DocumentStore documents) {
    public const int MaxResults = 50;

    /// <summary>
    ///     The most relevant documents first; <see langword="null" /> when nothing is indexed.
    /// </summary>
    public async Task<IReadOnlyList<SearchResult>?> SearchAsync(string text) {
        // Lucene is synchronous and would block the page.
        var hits = await Task.Run(() => index.Search(text, MaxResults));

        if (hits is null) {
            return null;
        }

        var collectionNames = await documents.ListCollectionNamesAsync(hits.Select(hit => hit.DocumentId));

        // An entry without a row has no collection to show.
        return [.. hits.Where(hit => collectionNames.ContainsKey(hit.DocumentId))
                       .Select(hit => new SearchResult(hit.DocumentId, hit.FileName, collectionNames[hit.DocumentId], hit.Snippet))];
    }

    /// <summary>
    ///     A document with the words of a search apart; <see langword="null" /> when it has no row or is not in the index.
    /// </summary>
    public async Task<IndexedDocument?> ReadAsync(Guid documentId, string searchText) {
        var file = await documents.FindAsync(documentId);

        if (file is null) {
            return null;
        }

        var text = await Task.Run(() => index.Read(documentId, searchText));

        return text is null ? null : new IndexedDocument(file, text);
    }
}
