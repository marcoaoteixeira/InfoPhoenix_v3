using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;
using Microsoft.Extensions.Configuration;
using Nameless.InfoPhoenix.Web.Infrastructure;

namespace Nameless.InfoPhoenix.Web.Indexing;

// DocumentIndex is created directly: InfoPhoenixWebFactory returns from Dispose while the host still holds the index.
public sealed class DocumentIndexTests : IDisposable {
    private readonly AppPaths _paths = new(new ConfigurationBuilder()
        .AddInMemoryCollection([new(AppPaths.DataDirectoryKey,
                                    Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N")))])
        .Build());

    public void Dispose() {
        if (System.IO.Directory.Exists(_paths.DataDirectory)) {
            System.IO.Directory.Delete(_paths.DataDirectory, recursive: true);
        }
    }

    [Theory]
    [InlineData("coleção", "colecao")]
    [InlineData("colecao", "coleção")]
    [InlineData("COLEÇÃO", "colecao")]
    [InlineData("coleções", "colecao")]
    [InlineData("imagens", "imagem")]
    [InlineData("jornais", "jornal")]
    [InlineData("comprou", "comprar")]
    public void Save_WhenSearchingAnotherFormOfTheWord_ThenFindsTheDocument(string text, string search) {
        // arrange
        using var index = new DocumentIndex(_paths);

        // act
        index.Save(Guid.NewGuid(), Guid.NewGuid(), "a.txt", text);
        index.Commit();

        // assert
        Assert.Single(Search(search));
    }

    [Fact]
    public void Save_WhenSearchingAnotherWord_ThenFindsNothing() {
        // arrange
        using var index = new DocumentIndex(_paths);

        // act
        index.Save(Guid.NewGuid(), Guid.NewGuid(), "a.txt", "contrato");
        index.Commit();

        // assert
        Assert.Empty(Search("coleção"));
    }

    [Theory]
    [InlineData("não")]
    [InlineData("nao")]
    public void Analyzer_WhenTheTextIsAStopWord_ThenGivesNoTerms(string text) {
        // arrange
        using var analyzer = PortugueseText.CreateAnalyzer();
        using var stream = analyzer.GetTokenStream(DocumentIndex.TextField, text);

        // act
        stream.Reset();
        var hasTerm = stream.IncrementToken();
        stream.End();

        // assert
        Assert.False(hasTerm);
    }

    [Fact]
    public void Save_WhenTheIdIsAlreadyThere_ThenReplacesTheDocument() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var documentId = Guid.NewGuid();
        var collectionId = Guid.NewGuid();
        index.Save(documentId, collectionId, "antigo.txt", "contrato");

        // act
        index.Save(documentId, collectionId, "novo.txt", "jornal");
        index.Commit();

        // assert
        var document = Assert.Single(Search("*:*"));
        Assert.Empty(Search("contrato"));
        Assert.Single(Search("jornal"));
        Assert.Equal("novo.txt", document.Get(DocumentIndex.FileNameField));
        Assert.Equal("jornal", document.Get(DocumentIndex.TextField));
    }

    [Fact]
    public void RemoveCollection_ThenKeepsOnlyTheOtherCollections() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var removed = Guid.NewGuid();
        var kept = Guid.NewGuid();
        var keptDocument = Guid.NewGuid();
        index.Save(Guid.NewGuid(), removed, "a.txt", "jornal");
        index.Save(Guid.NewGuid(), removed, "b.txt", "jornal");
        index.Save(keptDocument, kept, "c.txt", "jornal");

        // act
        index.RemoveCollection(removed);
        index.Commit();

        // assert
        Assert.Equal([keptDocument.ToString()], Search("*:*").Select(document => document.Get(DocumentIndex.DocumentIdField)));
        Assert.Single(Search("jornal"));
    }

    [Fact]
    public void Remove_ThenKeepsTheOtherDocumentsOfTheCollection() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var collectionId = Guid.NewGuid();
        var removed = Guid.NewGuid();
        var kept = Guid.NewGuid();
        index.Save(removed, collectionId, "a.txt", "jornal");
        index.Save(kept, collectionId, "b.txt", "jornal");
        index.Commit();

        // act
        index.Remove(removed);
        index.Remove(Guid.NewGuid());

        // assert
        Assert.Equal([kept], index.ListDocumentIds(collectionId));
    }

    [Fact]
    public void Dispose_AfterACommit_ThenTheDocumentIsStillThere() {
        // arrange
        var documentId = Guid.NewGuid();
        var collectionId = Guid.NewGuid();

        using (var index = new DocumentIndex(_paths)) {
            index.Save(documentId, collectionId, "a.txt", "jornal");

            // act
            index.Commit();
        }

        // assert
        using var reopened = new DocumentIndex(_paths);
        Assert.Equal([documentId], reopened.ListDocumentIds(collectionId));
    }

    [Fact]
    public void Dispose_WithoutACommit_ThenTheDocumentIsStillThere() {
        // arrange
        var documentId = Guid.NewGuid();
        var collectionId = Guid.NewGuid();

        // act
        using (var index = new DocumentIndex(_paths)) {
            index.Save(documentId, collectionId, "a.txt", "jornal");
        }

        // assert
        using var reopened = new DocumentIndex(_paths);
        Assert.Equal([documentId], reopened.ListDocumentIds(collectionId));
    }

    [Fact]
    public void ListDocumentIds_WhenThereIsNoIndexFolder_ThenIsEmpty() {
        // arrange
        using var index = new DocumentIndex(_paths);

        // act & assert
        Assert.Empty(index.ListDocumentIds(Guid.NewGuid()));
    }

    // Reads what is on disk, so only committed changes are seen.
    private List<Document> Search(string search) {
        using var directory = FSDirectory.Open(_paths.IndexDirectory);
        using var reader = DirectoryReader.Open(directory);
        using var analyzer = PortugueseText.CreateAnalyzer();
        var query = new QueryParser(LuceneVersion.LUCENE_48, DocumentIndex.TextField, analyzer).Parse(search);
        var searcher = new IndexSearcher(reader);

        return searcher.Search(query, 10).ScoreDocs.Select(hit => searcher.Doc(hit.Doc)).ToList();
    }
}
