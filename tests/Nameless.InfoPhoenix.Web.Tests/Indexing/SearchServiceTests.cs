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
                     results!.Items.Select(result => (result.FileName, result.CollectionName)));
        Assert.Equal([100, 86, 60], results.Items.Select(result => result.Relevance));
        Assert.Equal(3, results.Items[0].Snippet.Count(part => part.IsMatch));
        var rows = await _factory.Services.GetRequiredService<DocumentStore>().ListAsync(a, Ct);
        Assert.Equal(rows.Single(row => row.FilePath == "tres.txt").Id, results.Items[0].DocumentId);
    }

    [Fact]
    public async Task SearchAsync_WhenAFileNameHasTheWord_ThenTheOtherDocumentsKeepAUsefulRelevance() {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        var otherWords = string.Concat(Enumerable.Repeat(" banana", 4_800));
        var text = "contrato contrato contrato contrato contrato" + otherWords;

        foreach (var number in Enumerable.Range(0, 10)) {
            await AddDocumentAsync(collectionId, $"{number}.txt", text);
        }

        await AddDocumentAsync(collectionId, "so o nome contrato.txt", otherWords);
        await AddDocumentAsync(collectionId, "contrato.txt", text);

        // act
        var results = await Service.SearchAsync("contrato");

        // assert
        Assert.Equal(12, results!.Items.Count);
        Assert.Equal(["contrato.txt", "so o nome contrato.txt"], results.Items.Take(2).Select(result => result.FileName));
        Assert.Equal([100, 56, .. Enumerable.Repeat(44, 10)], results.Items.Select(result => result.Relevance));
    }

    [Theory]
    [InlineData(200, false)]
    [InlineData(201, true)]
    public async Task SearchAsync_WhenManyDocumentsMatch_ThenGivesUpTo200AndTellsIfThereAreMore(int count, bool hasMore) {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        var rows = Enumerable.Range(0, count)
                             .Select(number => Row(collectionId, $"{number}.txt"))
                             .ToList();
        await _factory.Services.GetRequiredService<DocumentStore>().AddAsync(rows, Ct);

        foreach (var row in rows) {
            Index.Save(row.Id, collectionId, row.FilePath, "contrato");
        }

        // act
        var results = await Service.SearchAsync("contrato");

        // assert
        Assert.Equal(200, results!.Items.Count);
        Assert.Equal(hasMore, results.HasMore);
    }

    [Fact]
    public async Task SearchAsync_WhenAnEntryHasNoRow_ThenItIsSkipped() {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        await AddDocumentAsync(collectionId, "um.txt", "contrato banana caqui");
        Index.Save(Guid.NewGuid(), collectionId, "orfao.txt", "contrato contrato contrato"); // scores higher

        // act
        var results = await Service.SearchAsync("contrato");

        // assert
        var result = Assert.Single(results!.Items);
        Assert.Equal("um.txt", result.FileName);
        Assert.Equal(100, result.Relevance);
    }

    [Fact]
    public async Task SearchAsync_WhenTheRowHasADate_ThenGivesIt() {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        var indexedAt = new DateTimeOffset(2026, 1, 15, 1, 30, 0, TimeSpan.Zero);
        var row = Row(collectionId, "um.txt");
        row.LastIndexedAt = indexedAt;
        await _factory.Services.GetRequiredService<DocumentStore>().AddAsync([row], Ct);
        Index.Save(row.Id, collectionId, row.FilePath, "contrato");

        // act
        var results = await Service.SearchAsync("contrato");

        // assert
        Assert.Equal(indexedAt, Assert.Single(results!.Items).IndexedAt);
    }

    [Fact]
    public async Task SearchAsync_WhenTheRowHasNoDate_ThenGivesTheTimeOfTheSearch() {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        await AddDocumentAsync(collectionId, "um.txt", "contrato");
        var before = DateTimeOffset.UtcNow;

        // act
        var results = await Service.SearchAsync("contrato");

        // assert
        Assert.InRange(Assert.Single(results!.Items).IndexedAt, before, DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task SearchAsync_WhenADocumentScoresFarBelowTheBest_ThenItsRelevanceIsOne() {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        await AddDocumentAsync(collectionId, "a.txt", "contrato");
        await AddDocumentAsync(collectionId, "b.txt", "contrato" + string.Concat(Enumerable.Repeat(" banana", 200_000)));

        // The length of a text counts against the average one: with only two documents the long one would show 36%.
        foreach (var number in Enumerable.Range(0, 400)) {
            Index.Save(Guid.NewGuid(), collectionId, $"{number}.txt", "banana");
        }

        // act
        var results = await Service.SearchAsync("contrato");

        // assert
        Assert.Equal([100, 1], results!.Items.Select(result => result.Relevance));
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
        Assert.Empty(withoutMatch.Items);
    }

    [Fact]
    public async Task ReadAsync_WhenTheRowAndTheEntryExist_ThenGivesThePathAndTheText() {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        var row = Row(collectionId, @"C:\A\um.txt");
        await _factory.Services.GetRequiredService<DocumentStore>().AddAsync([row], Ct);
        Index.Save(row.Id, collectionId, "um.txt", "um contrato");

        // act
        var document = await Service.ReadAsync(row.Id, "contrato");

        // assert
        Assert.NotNull(document);
        Assert.Equal(@"C:\A\um.txt", document.File.FilePath);
        Assert.Equal([new SnippetPart("um ", IsMatch: false), new SnippetPart("contrato", IsMatch: true)], document.Text);
    }

    [Fact]
    public async Task ReadAsync_WhenTheRowOrTheEntryIsMissing_ThenIsNull() {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        var withoutEntry = Row(collectionId, "um.txt");
        await _factory.Services.GetRequiredService<DocumentStore>().AddAsync([withoutEntry], Ct);
        var withoutRow = Guid.NewGuid();
        Index.Save(withoutRow, collectionId, "orfao.txt", "contrato");

        // act
        var first = await Service.ReadAsync(withoutEntry.Id, "contrato");
        var second = await Service.ReadAsync(withoutRow, "contrato");

        // assert
        Assert.Null(first);
        Assert.Null(second);
    }

    [Theory]
    [InlineData("alvo", "alvo")]
    [InlineData("alvo beta gama delta", "alvo_beta_gama_delta")]
    public async Task SearchAsync_WhenTermsAreEmphasized_ThenTheirDocumentsComeFirst(string words, string fileName) {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        await AddDocumentAsync(collectionId, $"{fileName}.txt", string.Join(' ', Enumerable.Repeat(words, 50)));
        await AddDocumentAsync(collectionId, "um.txt", $"{words} praia" + string.Concat(Enumerable.Repeat(" banana", 4_000)));
        await AddDocumentAsync(collectionId, "dois.txt", $"{words} barco" + string.Concat(Enumerable.Repeat(" banana", 500)));

        // act
        var results = await Service.SearchAsync($"{words} +(praia;barco)");

        // assert
        Assert.Equal(["dois.txt", "um.txt", $"{fileName}.txt"], results!.Items.Select(result => result.FileName));
        Assert.Equal(100, results.Items[0].Relevance);
        var relevances = results.Items.Select(result => result.Relevance).ToList();
        Assert.Equal(relevances.OrderDescending(), relevances);
    }

    [Fact]
    public async Task SearchAsync_WhenNoDocumentHasTheEmphasizedTerm_ThenTheResultsAreTheSame() {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        await AddDocumentAsync(collectionId, "um.txt", "alvo banana caqui");
        await AddDocumentAsync(collectionId, "dois.txt", "alvo alvo banana");
        await AddDocumentAsync(collectionId, "tres.txt", "alvo alvo alvo");

        // act
        var without = await Service.SearchAsync("alvo");
        var with = await Service.SearchAsync("alvo +(inexistente)");

        // assert
        Assert.Equal(without!.Items.Select(result => (result.DocumentId, result.Relevance)),
                     with!.Items.Select(result => (result.DocumentId, result.Relevance)));
    }

    [Fact]
    public async Task SearchAsync_WhenAPartOfAWordIsSearched_ThenMoreMatchesAreMoreRelevant() {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        await AddDocumentAsync(collectionId, "uma.txt", "contrato banana banana banana");
        await AddDocumentAsync(collectionId, "tres.txt", "contrato contratante subcontratado banana");
        await AddDocumentAsync(collectionId, "duas.txt", "contrato contratante banana banana");
        await AddDocumentAsync(collectionId, "contrato.txt", "banana banana banana banana");

        // act
        var results = await Service.SearchAsync("*(contrat)");

        // assert
        Assert.Equal(["contrato.txt", "tres.txt", "duas.txt", "uma.txt"], results!.Items.Select(result => result.FileName));
        var relevances = results.Items.Select(result => result.Relevance).ToList();
        Assert.Equal(100, relevances[0]);
        Assert.Equal(relevances.Distinct().OrderDescending(), relevances);
    }

    [Fact]
    public async Task SearchAsync_WhenAPartFindsOnlyOneWord_ThenTheRelevanceIsTheSameAsForTheWord() {
        // arrange
        var collectionId = await AddCollectionAsync("A", position: 0);
        await AddDocumentAsync(collectionId, "uma.txt", "contrato banana banana");
        await AddDocumentAsync(collectionId, "tres.txt", "contrato contrato contrato");
        await AddDocumentAsync(collectionId, "duas.txt", "contrato contrato banana");
        await AddDocumentAsync(collectionId, "contrato.txt", "banana banana banana");

        // act
        var word = await Service.SearchAsync("contrato");
        var part = await Service.SearchAsync("*(contrat)");

        // assert
        Assert.Equal(4, word!.Items.Count);
        Assert.Equal(word.Items.Select(result => (result.DocumentId, result.Relevance)),
                     part!.Items.Select(result => (result.DocumentId, result.Relevance)));
    }

    [Theory]
    [InlineData("-(casa)", false)]
    [InlineData("+(casa) -(praia)", false)]
    [InlineData("+()", false)]
    [InlineData("de +(casa)", false)]
    [InlineData("-(garagem", true)]
    [InlineData("*()", false)]
    [InlineData("*(;)", false)]
    [InlineData("*(*)", false)]
    [InlineData("*(.)", false)]
    [InlineData("*(de)", false)]
    [InlineData("*(contrat)", true)]
    [InlineData("*(contrat", true)]
    [InlineData("contrato *()", true)]
    public void HasWords_ThenTellsIfThereIsAWordOutsideThePatterns(string search, bool expected) {
        // act
        var hasWords = SearchService.HasWords(search);

        // assert
        Assert.Equal(expected, hasWords);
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
