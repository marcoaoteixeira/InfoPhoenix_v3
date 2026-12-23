using Microsoft.Extensions.DependencyInjection;
using Nameless.InfoPhoenix.Web.Collections;
using Nameless.InfoPhoenix.Web.Documents;

namespace Nameless.InfoPhoenix.Web.Indexing;

public sealed class SearchServiceTests : IAsyncDisposable {
    private readonly InfoPhoenixWebFactory _factory = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DocumentIndex Index => _factory.Services.GetRequiredService<DocumentIndex>();

    private SearchService Service => _factory.Services.GetRequiredService<SearchService>();

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task SearchAsync_WhenTwoCollectionsMatch_ThenOrdersByRelevanceWithTheirNames() {
        // arrange
        var a = await AddCollectionAsync("A", position: 0);
        var b = await AddCollectionAsync("B", position: 1);
        await AddDocumentAsync(a, "um.txt", "contrato banana caqui");
        await AddDocumentAsync(a, "tres.txt", "contrato contrato contrato");
        await AddDocumentAsync(b, "dois.txt", "contrato contrato banana");

        // act
        var results = await Service.SearchAsync("contrato");

        // assert
        Assert.Equal([("tres.txt", "A"), ("dois.txt", "B"), ("um.txt", "A")],
                     results!.Select(result => (result.FileName, result.CollectionName)));
        Assert.Equal(3, results![0].Snippet.Count(part => part.IsMatch));
    }

    [Fact]
    public async Task SearchAsync_WhenMoreDocumentsMatch_ThenGivesTheMaximum() {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        var rows = Enumerable.Range(0, SearchService.MaxResults + 1)
                             .Select(number => Row(collectionId, $"{number}.txt"))
                             .ToList();
        await _factory.Services.GetRequiredService<DocumentStore>().AddAsync(rows, Ct);

        foreach (var row in rows) {
            Index.Save(row.Id, collectionId, row.FilePath, "contrato");
        }

        // act
        var results = await Service.SearchAsync("contrato");

        // assert
        Assert.Equal(50, results!.Count);
    }

    [Fact]
    public async Task SearchAsync_WhenAnEntryHasNoRow_ThenItIsSkipped() {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        await AddDocumentAsync(collectionId, "um.txt", "contrato");
        Index.Save(Guid.NewGuid(), collectionId, "orfao.txt", "contrato");

        // act
        var results = await Service.SearchAsync("contrato");

        // assert
        Assert.Equal("um.txt", Assert.Single(results!).FileName);
    }

    [Fact]
    public async Task SearchAsync_WhenNothingIsIndexed_ThenIsNull() {
        // act
        var beforeIndexing = await Service.SearchAsync("jornal");
        Index.Save(Guid.NewGuid(), Guid.NewGuid(), "a.txt", "contrato");
        var withoutMatch = await Service.SearchAsync("jornal");

        // assert
        Assert.Null(beforeIndexing);
        Assert.NotNull(withoutMatch);
        Assert.Empty(withoutMatch);
    }

    private static DocumentFile Row(Guid collectionId, string fileName) => new() {
        Id = Guid.NewGuid(),
        CollectionId = collectionId,
        FilePath = fileName,
        FileModifiedAt = DateTime.UtcNow
    };

    private async Task<Guid> AddCollectionAsync(string name, int position) {
        var collection = new Collection { Id = Guid.NewGuid(), Name = name, DirectoryPath = $@"C:\{name}", Position = position };
        await _factory.Services.GetRequiredService<CollectionStore>().AddAsync(collection, Ct);

        return collection.Id;
    }

    private async Task AddDocumentAsync(Guid collectionId, string fileName, string text) {
        var row = Row(collectionId, fileName);
        await _factory.Services.GetRequiredService<DocumentStore>().AddAsync([row], Ct);
        Index.Save(row.Id, collectionId, fileName, text);
    }
}
