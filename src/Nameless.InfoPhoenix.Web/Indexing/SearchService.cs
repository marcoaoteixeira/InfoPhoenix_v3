using Nameless.InfoPhoenix.Web.Documents;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     A document found, with the name of its collection. <see cref="Relevance" /> is a percentage of the best result,
///     or <see langword="null" /> when the search only excludes.
/// </summary>
public sealed record SearchResult(Guid DocumentId, string FileName, string CollectionName, int? Relevance,
                                  IReadOnlyList<SnippetPart> Snippet);

/// <summary>
///     The results of a search; <see cref="HasMore" /> when only the most relevant ones are given.
/// </summary>
public sealed record SearchResults(IReadOnlyList<SearchResult> Items, bool HasMore);

/// <summary>
///     An indexed document: its row, the name of its collection, the full path of its file and its whole text, with the
///     words searched apart.
/// </summary>
public sealed record IndexedDocument(DocumentFile File, string CollectionName, string FilePath,
                                     IReadOnlyList<SnippetPart> Text) {
    /// <summary>
    ///     When the document was indexed. A row has no date while its document is being indexed for the first time, and
    ///     then this is the current time.
    /// </summary>
    public DateTimeOffset IndexedAt => File.LastIndexedAt ?? DateTimeOffset.UtcNow;
}

/// <summary>
///     Searches the documents of all collections.
/// </summary>
public sealed class SearchService(DocumentIndex index, DocumentStore documents) {
    public const int MaxResults = 200;

    /// <summary>
    ///     Whether a search has something to search for, or to exclude.
    /// </summary>
    public static bool HasTerms(string text) {
        using var analyzer = PortugueseText.CreateAnalyzer();
        var search = SearchQuery.Parse(analyzer, text);

        return search.Terms.Count > 0 || search.Excluded.Count > 0;
    }

    /// <summary>
    ///     The most relevant documents first; <see langword="null" /> when nothing is indexed.
    /// </summary>
    public async Task<SearchResults?> SearchAsync(string text) {
        // Lucene is synchronous and would block the page. One more than shown, to know whether there are more.
        var hits = await Task.Run(() => index.Search(text, MaxResults + 1));

        if (hits is null) {
            return null;
        }

        var names = await documents.ListCollectionNamesAsync(hits.Select(hit => hit.DocumentId));

        // An entry without a row has no collection to show.
        var found = hits.Where(hit => names.ContainsKey(hit.DocumentId)).ToList();
        var items = found.Take(MaxResults)
                         .Select(hit => {
                             int? relevance = hit.Score is { } score && found[0].Score is { } best
                                 ? Math.Max(1, (int)Math.Round(100 * score / best))
                                 : null;

                             return new SearchResult(hit.DocumentId, hit.FileName, names[hit.DocumentId], relevance, hit.Snippet);
                         })
                         .ToList();

        return new SearchResults(items, found.Count > MaxResults);
    }

    /// <summary>
    ///     A document with the words of a search apart; <see langword="null" /> when it has no row or is not in the index.
    /// </summary>
    public async Task<IndexedDocument?> ReadAsync(Guid documentId, string searchText) {
        if (await documents.FindAsync(documentId) is not var (file, collectionName, filePath)) {
            return null;
        }

        var text = await Task.Run(() => index.Read(documentId, searchText));

        return text is null ? null : new IndexedDocument(file, collectionName, filePath, text);
    }
}
