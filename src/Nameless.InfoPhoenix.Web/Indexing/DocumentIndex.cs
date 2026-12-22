using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;
using Nameless.InfoPhoenix.Web.Infrastructure;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     The search index of the application. It is opened at first use, and changes are written to disk on
///     <see cref="Commit" /> or <see cref="Dispose" />. Safe to use from several threads.
/// </summary>
public sealed class DocumentIndex(AppPaths paths) : IDisposable {
    internal const string DocumentIdField = "documentId";
    internal const string CollectionIdField = "collectionId";
    internal const string FileNameField = "fileName";
    internal const string TextField = "text";

    private readonly Lazy<IndexWriter> _writer = new(() => new IndexWriter(
        FSDirectory.Open(paths.IndexDirectory),
        new IndexWriterConfig(LuceneVersion.LUCENE_48, PortugueseText.CreateAnalyzer())));

    /// <summary>
    ///     Adds a document, or replaces the one with the same id.
    /// </summary>
    public void Save(Guid documentId, Guid collectionId, string fileName, string text) {
        _writer.Value.UpdateDocument(new Term(DocumentIdField, documentId.ToString()), new Document {
            new StringField(DocumentIdField, documentId.ToString(), Field.Store.YES),
            new StringField(CollectionIdField, collectionId.ToString(), Field.Store.YES),
            new StoredField(FileNameField, fileName),
            new TextField(TextField, text, Field.Store.YES)
        });
    }

    /// <summary>
    ///     Removes a document. An unknown id is not an error.
    /// </summary>
    public void Remove(Guid documentId) {
        _writer.Value.DeleteDocuments(new Term(DocumentIdField, documentId.ToString()));
    }

    /// <summary>
    ///     Removes all documents of a collection. An unknown id is not an error.
    /// </summary>
    public void RemoveCollection(Guid collectionId) {
        _writer.Value.DeleteDocuments(new Term(CollectionIdField, collectionId.ToString()));
    }

    /// <summary>
    ///     Writes the pending changes to disk.
    /// </summary>
    public void Commit() {
        _writer.Value.Commit();
    }

    /// <summary>
    ///     Ids of the documents of a collection, including changes not yet committed.
    /// </summary>
    public IReadOnlySet<Guid> ListDocumentIds(Guid collectionId) {
        using var reader = DirectoryReader.Open(_writer.Value, applyAllDeletes: true);
        var searcher = new IndexSearcher(reader);
        var hits = searcher.Search(new TermQuery(new Term(CollectionIdField, collectionId.ToString())), int.MaxValue);
        var fields = new HashSet<string> { DocumentIdField };

        return hits.ScoreDocs
                   .Select(hit => Guid.Parse(searcher.Doc(hit.Doc, fields).Get(DocumentIdField)))
                   .ToHashSet();
    }

    /// <summary>
    ///     Commits the pending changes and closes the index.
    /// </summary>
    public void Dispose() {
        if (!_writer.IsValueCreated) {
            return;
        }

        _writer.Value.Dispose();
        _writer.Value.Directory.Dispose();
    }
}
