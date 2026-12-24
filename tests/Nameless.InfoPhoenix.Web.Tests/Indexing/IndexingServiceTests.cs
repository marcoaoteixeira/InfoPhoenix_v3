using Lucene.Net.Index;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nameless.InfoPhoenix.Web.Collections;
using Nameless.InfoPhoenix.Web.Documents;
using Nameless.InfoPhoenix.Web.Infrastructure;
using FSDirectory = Lucene.Net.Store.FSDirectory;

namespace Nameless.InfoPhoenix.Web.Indexing;

// Everything that opens the index is created here: a second DocumentIndex (the factory's) could not open it.
public sealed class IndexingServiceTests : IAsyncDisposable {
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LargeLimit = TimeSpan.FromSeconds(60);

    private readonly InfoPhoenixWebFactory _factory = new();
    private readonly BlockingReader _blocking = new();
    private readonly CapturingLogger _logger = new();
    private readonly CollectionStore _collections;
    private readonly DocumentStore _documents;
    private readonly AppPaths _paths;
    private DocumentIndex _index;
    private IndexingService _service;
    private CollectionService _collectionService;

    public IndexingServiceTests() {
        _collections = _factory.Services.GetRequiredService<CollectionStore>();
        _documents = _factory.Services.GetRequiredService<DocumentStore>();
        _paths = _factory.Services.GetRequiredService<AppPaths>();
        (_index, _service, _collectionService) = Create();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync() {
        // First: a failed test can leave a read that ignores the cancel.
        _blocking.Release.TrySetResult();
        _service.Cancel();

        // Not the test's token: the run must end before the index closes, also when the test was cancelled.
        await _service.Running.WaitAsync(Limit, CancellationToken.None);

        _index.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task WhenRunningTwice_ThenTheSecondRunOnlySkips() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "um.txt", "abacaxi");
        Write(folder, "dois.txt", "banana");
        Write(folder, "tres.txt", "caqui");
        Write(folder, "arquivo.zip", "damasco");
        Write(folder, "~$um.txt", "left by Office while the document is open");
        Write(Directory.CreateDirectory(Path.Combine(folder, "sub")).FullName, "quatro.txt", "embauba");

        // act
        var first = await RunAsync(id);
        var rows = await RowsAsync(id);
        var second = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Indexed = 3, Unsupported = 1 }, first);
        Assert.Equal(new IndexingResult(id) { Skipped = 3, Unsupported = 1 }, second);
        Assert.Equal(2, _blocking.Closed); // once for each run
        Assert.Equal(rows, await RowsAsync(id));
        Assert.Equal(["abacaxi", "banana", "caqui"], DiskEntries().Select(entry => entry.Text).Order());
    }

    [Fact]
    public async Task WhenFilesAreAddedChangedAndRemoved_ThenOnlyThoseAreProcessed() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        var changed = Write(folder, "um.txt", "abacaxi");
        var removed = Write(folder, "dois.txt", "banana");
        var untouched = Write(folder, "tres.txt", "caqui");
        Write(folder, "arquivo.zip", "damasco");
        await RunAsync(id);
        var before = await RowsAsync(id);
        Write(folder, "quatro.txt", "embauba");
        Write(folder, "um.txt", "figo");
        File.SetLastWriteTimeUtc(changed, new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc));
        File.Delete(removed);

        // act
        var result = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Indexed = 2, Removed = 1, Skipped = 1, Unsupported = 1 }, result);
        var rows = await RowsAsync(id);
        var entries = DiskEntries();
        Assert.Equal(["caqui", "embauba", "figo"], entries.Select(entry => entry.Text).Order());
        Assert.Equal(rows.Select(row => row.Id).Order(), entries.Select(entry => entry.DocumentId).Order());
        Assert.Equal(before.Single(row => row.FilePath == changed).Id, entries.Single(entry => entry.Text == "figo").DocumentId);
        Assert.Equal(before.Single(row => row.FilePath == untouched), rows.Single(row => row.FilePath == untouched));
    }

    [Fact]
    public async Task WhenFilesCannotBeRead_ThenTheyAreCountedAndTheOthersAreIndexed() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        var a = Write(folder, "a.txt", "abacaxi");
        Write(folder, "y.txt", "banana");
        await RunAsync(id);
        var oldA = (await RowsAsync(id)).Single(row => row.FilePath == a);
        Write(folder, "a.txt", "caqui");
        File.SetLastWriteTimeUtc(a, new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc));
        var b = Write(folder, "b.txt", "damasco");
        Write(folder, "z.txt", "embauba");
        IndexingResult locked;

        // act
        using (new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.None))
        using (new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.None)) {
            locked = await RunAsync(id);
        }

        var rows = await RowsAsync(id);
        var entries = DiskEntries();
        var date = await LastIndexedAtAsync(id);
        var unlocked = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Indexed = 1, Skipped = 1, Failed = 2 }, locked);
        Assert.Equal(oldA, rows.Single(row => row.FilePath == a));
        Assert.Null(rows.Single(row => row.FilePath == b).LastIndexedAt);
        Assert.Equal(["abacaxi", "banana", "embauba"], entries.Select(entry => entry.Text).Order());
        Assert.All([a, b], path => Assert.Single(_logger.Problems, message => message.Contains(path, StringComparison.Ordinal)));
        Assert.NotNull(date);
        Assert.Equal(new IndexingResult(id) { Indexed = 2, Skipped = 2 }, unlocked);
        Assert.Equal(["banana", "caqui", "damasco", "embauba"], DiskEntries().Select(entry => entry.Text).Order());
    }

    [Fact]
    public async Task WhenTheFolderIsGone_ThenNothingIsRemoved() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var (b, folderB) = await AddCollectionAsync("b");
        Write(folderA, "um.txt", "abacaxi");
        Write(folderA, "dois.txt", "banana");
        Write(folderB, "tres.txt", "caqui");
        await RunAsync(a);
        await RunAsync(b);
        var rows = await RowsAsync(a);
        var entries = DiskEntries(a);
        var date = await LastIndexedAtAsync(a);
        Directory.Move(folderA, folderA + "-moved");

        // act
        var resultA = await RunAsync(a);
        var resultB = await RunAsync(b);

        // assert
        Assert.Equal(new IndexingResult(a) { Error = IndexingError.FolderUnavailable }, resultA);
        Assert.Equal(new IndexingResult(b) { Skipped = 1 }, resultB);
        Assert.Equal(rows, await RowsAsync(a));
        Assert.Equal(entries, DiskEntries(a));
        Assert.Equal(date, await LastIndexedAtAsync(a));
    }

    [Fact]
    public async Task WhenTheCollectionIsUnknown_ThenCollectionNotFound() {
        // arrange
        var id = Guid.NewGuid();

        // act
        var result = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Error = IndexingError.CollectionNotFound }, result);
    }

    [Fact]
    public async Task WhenCancelled_ThenTheWorkDoneIsKeptAndTheNextRunCompletesIt() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "1.txt", "abacaxi");
        Write(folder, "2.block", "banana");
        Write(folder, "3.block", "caqui");
        await StartBlockedAsync(id);
        var dateWhileRunning = await LastIndexedAtAsync(id);

        // act
        _service.Cancel();
        await WaitAsync(_service.Running);
        var cancelled = _service.LastResult;
        var entries = DiskEntries();
        var rows = await RowsAsync(id);
        var date = await LastIndexedAtAsync(id);
        _blocking.Release.SetResult();
        var next = await RunAsync(id);

        // assert
        Assert.Null(dateWhileRunning);
        Assert.Equal(new IndexingResult(id) { Cancelled = true, Indexed = 1 }, cancelled);
        Assert.Equal("abacaxi", Assert.Single(entries).Text);
        Assert.Equal("1.txt", Path.GetFileName(Assert.Single(rows, row => row.LastIndexedAt is not null).FilePath));
        Assert.Null(date);
        Assert.Equal(new IndexingResult(id) { Indexed = 2, Skipped = 1 }, next);
        Assert.Equal((await RowsAsync(id)).Select(row => row.Id).Order(), DiskEntries().Select(entry => entry.DocumentId).Order());
        Assert.Equal(3, DiskEntries().Select(entry => entry.DocumentId).Distinct().Count());
        Assert.NotNull(await LastIndexedAtAsync(id));
    }

    [Fact]
    public async Task WhenFiftyFilesAreRead_ThenTheyAreSavedBeforeTheRunEnds() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        foreach (var number in Enumerable.Range(0, 50)) {
            Write(folder, $"{number:00}.txt", $"palavra{number:00}");
        }

        Write(folder, "z.block", "ultima"); // listed after the others
        await StartBlockedAsync(id);

        // act
        var entriesWhileRunning = DiskEntries();
        var rowsWhileRunning = await RowsAsync(id);
        _blocking.Release.SetResult();
        await WaitAsync(_service.Running);

        // assert
        Assert.Equal(50, entriesWhileRunning.Count);
        Assert.Equal(50, rowsWhileRunning.Count(row => row.LastIndexedAt is not null));
        Assert.Equal(new IndexingResult(id) { Indexed = 51 }, _service.LastResult);
        var rows = await RowsAsync(id);
        Assert.All(rows, row => Assert.NotNull(row.LastIndexedAt));
        Assert.Equal(rows.Select(row => row.Id).Order(), DiskEntries().Select(entry => entry.DocumentId).Order());
        Assert.NotNull(await LastIndexedAtAsync(id));
    }

    // What a kill leaves: rows that were never dated, one of them with its text already committed to the index.
    [Fact]
    public async Task WhenAPreviousRunWasKilled_ThenItsFilesAreIndexedAgainWithoutDuplicates() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        var rows = new[] { Write(folder, "um.txt", "abacaxi"), Write(folder, "dois.txt", "banana") }
                  .Select(path => new DocumentFile {
                      Id = Guid.NewGuid(),
                      CollectionId = id,
                      FilePath = path,
                      FileModifiedAt = File.GetLastWriteTimeUtc(path)
                  })
                  .ToList();
        await _documents.AddAsync(rows, Ct);
        _index.Save(rows[0].Id, id, "um.txt", "antigo");
        _index.Commit();

        // act
        var first = await RunAsync(id);
        var second = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Indexed = 2 }, first);
        Assert.Equal(new IndexingResult(id) { Skipped = 2 }, second);
        Assert.Equal([(rows[0].Id, "abacaxi"), (rows[1].Id, "banana")],
                     DiskEntries().Select(entry => (entry.DocumentId, entry.Text)).OrderBy(entry => entry.Text));
    }

    [Fact]
    public async Task WhenTheCollectionIsRenamedDuringARun_ThenTheNameAndTheDateAreSaved() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "1.block", "abacaxi");
        var before = DateTimeOffset.UtcNow;
        await StartBlockedAsync(id);

        // act
        await WaitAsync(_collectionService.UpdateAsync(id, "Renamed", folder, Ct));
        _blocking.Release.SetResult();
        await WaitAsync(_service.Running);

        // assert
        Assert.Equal(new IndexingResult(id) { Indexed = 1 }, _service.LastResult);
        var collection = await _collections.GetAsync(id, Ct);
        Assert.Equal("Renamed", collection!.Name);
        Assert.True(collection.LastIndexedAt >= before);
    }

    [Fact]
    public async Task WhenTheIndexFolderIsGone_ThenEachCollectionIsIndexedAgain() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var (b, folderB) = await AddCollectionAsync("b");
        Write(folderA, "um.txt", "abacaxi");
        Write(folderA, "dois.txt", "banana");
        Write(folderB, "tres.txt", "caqui");
        await RunAsync(a);
        await RunAsync(b);
        var rowsA = (await RowsAsync(a)).Select(row => row.Id).Order().ToList();
        var rowsB = (await RowsAsync(b)).Select(row => row.Id).Order().ToList();
        _index.Dispose();
        Directory.Delete(_paths.IndexDirectory, recursive: true);
        (_index, _service, _collectionService) = Create();

        // act
        var resultA = await RunAsync(a);
        var resultB = await RunAsync(b);

        // assert
        Assert.Equal(new IndexingResult(a) { Indexed = 2 }, resultA);
        Assert.Equal(new IndexingResult(b) { Indexed = 1 }, resultB);
        Assert.Equal(rowsA, (await RowsAsync(a)).Select(row => row.Id).Order());
        Assert.Equal(rowsB, (await RowsAsync(b)).Select(row => row.Id).Order());
        Assert.Equal(rowsA, DiskEntries(a).Select(entry => entry.DocumentId).Order());
        Assert.Equal(rowsB, DiskEntries(b).Select(entry => entry.DocumentId).Order());
    }

    [Fact]
    public async Task WhenTheFolderHasAThousandFiles_ThenAllAreIndexed() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        foreach (var number in Enumerable.Range(0, 1000)) {
            Write(folder, $"{number}.txt", $"palavra{number}");
        }

        // act
        var first = await RunAsync(id, LargeLimit);
        var rows = await RowsAsync(id);
        var entries = DiskEntries();
        var second = await RunAsync(id, LargeLimit);

        // assert
        Assert.Equal(new IndexingResult(id) { Indexed = 1000 }, first);
        Assert.Equal(1000, rows.Count);
        Assert.All(rows, row => Assert.NotNull(row.LastIndexedAt));
        Assert.Equal(rows.Select(row => row.Id).Order(), entries.Select(entry => entry.DocumentId).Order());
        Assert.All(entries, entry => Assert.Equal("palavra" + Path.GetFileNameWithoutExtension(entry.FileName), entry.Text));
        Assert.Equal(new IndexingResult(id) { Skipped = 1000 }, second);
    }

    [Fact]
    public async Task WhenAPdfIsCorrupt_ThenItFailsAndTheRunGoesOn() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "1.pdf", "not a pdf");
        Write(folder, "2.txt", "abacaxi");

        // act
        var actual = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Indexed = 1, Failed = 1 }, actual);
    }

    [Fact]
    public async Task WhenAZippedDocumentIsNotAZip_ThenItFailsAndTheRunGoesOn() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "1.docx", "not a zip");
        Write(folder, "2.xps", "not a zip");
        Write(folder, "3.txt", "abacaxi");

        // act
        var actual = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Indexed = 1, Failed = 2 }, actual);
    }

    [Fact]
    public async Task WhenIndexingTheSampleDocuments_ThenOnlyTheSupportedFilesAreIndexed() {
        // arrange
        var samples = Path.Combine(FindRepositoryRoot(), "resources", "sample_docs");
        var expected = new Dictionary<string, (int Indexed, int Unsupported)> {
            ["lorem_ipsum"] = (1, 0),
            ["poems"] = (4, 0),
            ["proverbs"] = (4, 2),
            ["random"] = (50, 0),
            ["stories"] = (0, 1),
            ["texts"] = (0, 0)
        };
        foreach (var number in Enumerable.Range(1, 7)) {
            expected[Path.Combine("texts", $"Text_00{number}")] = (1, 0);
        }

        var actual = new Dictionary<string, IndexingResult>();

        // act
        foreach (var folder in Directory.GetDirectories(samples, "*", SearchOption.AllDirectories)) {
            var name = Path.GetRelativePath(samples, folder);
            actual[name] = await RunAsync(await AddCollectionForAsync(name, folder));
        }

        // assert
        Assert.Equal(expected.Keys.Order(), actual.Keys.Order());
        Assert.All(actual, pair => Assert.Equal(
            new IndexingResult(pair.Value.CollectionId) {
                Indexed = expected[pair.Key].Indexed,
                Unsupported = expected[pair.Key].Unsupported
            },
            pair.Value));
        var entries = DiskEntries();
        Assert.Equal(66, entries.Count);
        Assert.All(entries, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Text), entry.FileName));
        Assert.Equal(WordsOf("proverbs.txt"), WordsOf("proverbs.pdf"));
        Assert.Equal(WordsOf("proverbs.txt"), WordsOf("proverbs.docx"));
        Assert.Equal(WordsOf("proverbs.txt"), WordsOf("proverbs.xps"));

        string[] WordsOf(string fileName) {
            return Assert.Single(entries, entry => entry.FileName == fileName).Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        }
    }

    [Fact]
    public async Task WhenARunIsInProgress_ThenAnotherCannotStartAndTheProgressIsReported() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "1.txt", "abacaxi");
        Write(folder, "2.block", "banana");
        Write(folder, "3.txt", "caqui");
        var calls = new List<(IndexingProgress? Current, IndexingResult? LastResult)>();
        _service.Changed += () => calls.Add((_service.Current, _service.LastResult));
        await StartBlockedAsync(id);

        // act
        var error = _service.Start(Guid.NewGuid());
        var progress = _service.Current;
        _blocking.Release.SetResult();
        await WaitAsync(_service.Running);

        // assert
        Assert.Equal(IndexingError.AlreadyRunning, error);
        Assert.Equal(new IndexingProgress(id, Done: 1, Total: 3), progress);
        Assert.Equal(new IndexingResult(id) { Indexed = 3 }, _service.LastResult);
        Assert.Null(calls[^1].Current);
        Assert.Equal(_service.LastResult, calls[^1].LastResult);
    }

    [Fact]
    public async Task WhenTheIndexCannotBeOpened_ThenUnexpectedAndNothingChanges() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "um.txt", "abacaxi");
        await RunAsync(id);
        var rows = await RowsAsync(id);
        var date = await LastIndexedAtAsync(id);
        _index.Dispose();
        (_index, _service, _collectionService) = Create();
        using var other = new DocumentIndex(_paths);
        other.Commit();

        // act
        var result = await RunAsync(id);

        // assert
        Assert.Equal(2, _blocking.Closed); // also when the run fails
        Assert.Equal(new IndexingResult(id) { Error = IndexingError.Unexpected }, result);
        Assert.Equal(rows, await RowsAsync(id));
        Assert.Equal(date, await LastIndexedAtAsync(id));
        Assert.True(await WaitAsync(_collectionService.DeleteAsync(id, Ct)));
        Assert.Null(await _collections.GetAsync(id, Ct));
    }

    [Fact]
    public async Task WhenAnEntryHasNoRow_ThenTheNextRunRemovesIt() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var (b, folderB) = await AddCollectionAsync("b");
        Write(folderA, "um.txt", "abacaxi");
        Write(folderB, "dois.txt", "banana");
        await RunAsync(a);
        await RunAsync(b);
        var entriesB = DiskEntries(b);
        _index.Save(Guid.NewGuid(), a, "orfao.txt", "caqui");
        _index.Commit();

        // act
        var result = await RunAsync(a);

        // assert
        Assert.Equal(new IndexingResult(a) { Skipped = 1 }, result);
        Assert.Equal("abacaxi", Assert.Single(DiskEntries(a)).Text);
        Assert.Equal(entriesB, DiskEntries(b));
    }

    [Fact]
    public async Task WhenTheWebStopsDuringARun_ThenTheRunEndsAsCancelled() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "1.txt", "abacaxi");
        Write(folder, "2.block", "banana");
        Write(folder, "3.block", "caqui"); // ignores the cancel too, so only the check before each file stops it
        _blocking.IgnoresCancellation = true;
        await StartBlockedAsync(id);

        // act
        var stop = ((IHostedService)_service).StopAsync(Ct);
        Assert.False(stop.IsCompleted);
        _blocking.Release.SetResult();
        await WaitAsync(stop);

        // assert
        Assert.True(_service.Running.IsCompleted);
        Assert.Equal(new IndexingResult(id) { Cancelled = true, Indexed = 2 }, _service.LastResult);
        Assert.Equal(1, _blocking.Closed);
    }

    [Fact]
    public void WhenTheWebIsBuilt_ThenTheHostedServiceIsTheSingleton() {
        // act
        var hosted = _factory.Services.GetServices<IHostedService>().OfType<IndexingService>();

        // assert
        Assert.Same(_factory.Services.GetRequiredService<IndexingService>(), Assert.Single(hosted));
    }

    [Theory]
    [InlineData("missing", CollectionError.PathNotFound)]
    [InlineData("b", CollectionError.PathTaken)]
    public async Task WhenTheNewPathIsRefused_ThenNothingIsRemoved(string name, CollectionError expected) {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        await AddCollectionAsync("b");
        Write(folderA, "um.txt", "abacaxi");
        await RunAsync(a);
        var rows = await RowsAsync(a);
        var entries = DiskEntries();
        var date = await LastIndexedAtAsync(a);

        // act
        var result = await WaitAsync(_collectionService.UpdateAsync(a, "a", Path.Combine(Path.GetDirectoryName(folderA)!, name), Ct));

        // assert
        Assert.Equal([expected], result.Errors);
        Assert.Equal(rows, await RowsAsync(a));
        Assert.Equal(entries, DiskEntries());
        Assert.Equal(date, await LastIndexedAtAsync(a));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenDeletingOrMovingTheCollectionBeingIndexed_ThenItsRunStopsAndItsDocumentsGo(bool delete) {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var (b, folderB) = await AddCollectionAsync("b");
        var other = Directory.CreateDirectory(Path.Combine(_factory.DataDirectory, "folders", "other")).FullName;
        var files = new[] { Write(folderA, "1.txt", "abacaxi"), Write(folderA, "2.txt", "banana") };
        Write(folderB, "tres.txt", "caqui");
        await RunAsync(a);
        await RunAsync(b);
        var entriesB = DiskEntries(b);
        var blocked = Write(folderA, "3.block", "damasco");
        var unread = Write(folderA, "4.txt", "embauba");
        _blocking.IgnoresCancellation = true;
        await StartBlockedAsync(a);
        IndexingResult? ended = null;
        _service.Changed += () => ended = _service.LastResult;

        // act
        Task change = delete
                          ? _collectionService.DeleteAsync(a, Ct)
                          : _collectionService.UpdateAsync(a, "a", other, Ct);
        Assert.False(change.IsCompleted);
        _blocking.Release.SetResult();
        await WaitAsync(change);

        // assert
        Assert.True(_service.Running.IsCompleted);
        Assert.Equal(new IndexingResult(a) { Cancelled = true, Indexed = 1, Skipped = 2 }, ended);
        Assert.Null(_service.LastResult);
        Assert.Empty(DiskEntries(a));
        Assert.Empty(await RowsAsync(a));
        Assert.Equal(entriesB, DiskEntries(b));
        Assert.Null((await _collections.GetAsync(a, Ct))?.LastIndexedAt);
        Assert.All([.. files, blocked, unread], path => Assert.True(File.Exists(path)));
    }

    [Fact]
    public async Task WhenDeletingAnotherCollection_ThenTheRunGoesOn() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var (b, folderB) = await AddCollectionAsync("b");
        Write(folderA, "um.txt", "abacaxi");
        await RunAsync(a);
        Write(folderB, "1.block", "banana");
        await StartBlockedAsync(b);

        // act
        await WaitAsync(_collectionService.DeleteAsync(a, Ct));
        var running = _service.Current?.CollectionId;
        _blocking.Release.SetResult();
        await WaitAsync(_service.Running);

        // assert
        Assert.Equal(b, running);
        Assert.Equal(new IndexingResult(b) { Indexed = 1 }, _service.LastResult);
        Assert.Equal("banana", Assert.Single(DiskEntries()).Text);
    }

    [Fact]
    public async Task WhenThePathChangesOnlyInCase_ThenNothingIsRemoved() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "um.txt", "abacaxi");
        Write(folder, "dois.txt", "banana");
        await RunAsync(id);
        var rows = await RowsAsync(id);
        var entries = DiskEntries();
        var date = await LastIndexedAtAsync(id);

        // act
        var result = await WaitAsync(_collectionService.UpdateAsync(id, "Renamed", folder.ToUpperInvariant(), Ct));

        // assert
        Assert.True(result.Succeeded);
        Assert.Equal(rows, await RowsAsync(id));
        Assert.Equal(entries, DiskEntries());
        Assert.Equal(date, await LastIndexedAtAsync(id));
        Assert.Equal(new IndexingResult(id) { Skipped = 2 }, await RunAsync(id));
    }

    [Fact]
    public async Task WhenDismissingTheLastResult_ThenItIsForgotten() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "um.txt", "abacaxi");
        await RunAsync(id);

        // act
        _service.DismissLastResult();

        // assert
        Assert.Null(_service.LastResult);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenDeletingOrMovingTheCollectionAfterItsRun_ThenItsResultIsForgotten(bool delete) {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        var other = Directory.CreateDirectory(Path.Combine(_factory.DataDirectory, "folders", "other")).FullName;
        Write(folder, "um.txt", "abacaxi");
        await RunAsync(id);

        // act
        await WaitAsync(delete
                            ? _collectionService.DeleteAsync(id, Ct)
                            : _collectionService.UpdateAsync(id, "a", other, Ct));

        // assert
        Assert.Null(_service.LastResult);
    }

    [Fact]
    public async Task WhenDeletingACollectionThatDidNotRunLast_ThenTheLastResultIsKept() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var (b, _) = await AddCollectionAsync("b");
        Write(folderA, "um.txt", "abacaxi");
        await RunAsync(a);

        // act
        await WaitAsync(_collectionService.DeleteAsync(b, Ct));

        // assert
        Assert.Equal(new IndexingResult(a) { Indexed = 1 }, _service.LastResult);
    }

    [Fact]
    public async Task WhenSeveralCollectionsAreStartedAtOnce_ThenOneRunsAndEachEndsWithItsOwnDocuments() {
        // arrange
        var collections = new List<(Guid Id, string Folder, List<string> Texts)>();

        foreach (var (name, count) in new[] { ("a", 3), ("b", 5), ("c", 8), ("d", 13) }) {
            var (id, folder) = await AddCollectionAsync(name);
            var texts = Enumerable.Range(0, count).Select(number => $"{name}palavra{number:00}").ToList();

            // The same file names in every folder. The first one holds whichever run is accepted.
            foreach (var (text, number) in texts.Select((text, number) => (text, number))) {
                Write(folder, number == 0 ? "00.block" : $"{number:00}.txt", text);
            }

            collections.Add((id, folder, texts));
        }

        // act
        var errors = await AtOnceAsync(collections.Count, number => _service.Start(collections[number].Id));
        var running = _service.Current?.CollectionId;
        _blocking.Release.SetResult(); // only now: no run can end before every Start has returned
        await WaitAsync(_service.Running);
        var results = new List<IndexingResult> { _service.LastResult! };

        foreach (var (collection, error) in collections.Zip(errors)) {
            if (error is not null) {
                results.Add(await RunAsync(collection.Id));
            }
        }

        // assert
        var accepted = Assert.Single(Enumerable.Range(0, errors.Length), number => errors[number] is null);
        Assert.Equal(collections[accepted].Id, running);
        Assert.Equal(3, errors.Count(error => error == IndexingError.AlreadyRunning));
        Assert.Equal(collections.Select(collection => new IndexingResult(collection.Id) { Indexed = collection.Texts.Count })
                                .OrderBy(result => result.CollectionId),
                     results.OrderBy(result => result.CollectionId));

        foreach (var (id, folder, texts) in collections) {
            var rows = await RowsAsync(id);
            var entries = DiskEntries(id);
            Assert.Equal(Directory.GetFiles(folder).Order(), rows.Select(row => row.FilePath).Order());
            Assert.Equal(rows.Select(row => row.Id).Order(), entries.Select(entry => entry.DocumentId).Order());
            Assert.Equal(texts.Order(), entries.Select(entry => entry.Text).Order());
        }

        Assert.Equal(collections.Sum(collection => collection.Texts.Count), DiskEntries().Count);
    }

    // The service runs one collection at a time; this proves that the index itself takes several writers.
    [Fact]
    public async Task WhenSeveralThreadsSaveAndCommitAtOnce_ThenEveryDocumentIsOnDiskOnce() {
        // arrange
        var documents = Enumerable.Range(0, 4)
                                  .Select(collection => (Id: Guid.NewGuid(), Number: collection))
                                  .Select(collection => Enumerable.Range(0, 100)
                                                                  .Select(number => new Entry(Guid.NewGuid(), collection.Id,
                                                                                              $"{number}.txt",
                                                                                              $"colecao{collection.Number} palavra{number}"))
                                                                  .ToList())
                                  .ToList();

        // act
        await AtOnceAsync(documents.Count, collection => {
            foreach (var (document, number) in documents[collection].Select((document, number) => (document, number))) {
                _index.Save(document.DocumentId, document.CollectionId, document.FileName, document.Text);

                // Commits of one thread fall among the saves of the others; the last one is after the last save.
                if (number % 10 == 9) {
                    _index.Commit();
                }
            }

            return true;
        });

        // assert
        Assert.Equal(documents.SelectMany(collection => collection).OrderBy(entry => entry.DocumentId), DiskEntries());
    }

    private (DocumentIndex, IndexingService, CollectionService) Create() {
        var index = new DocumentIndex(_paths);
        var service = new IndexingService(_collections, _documents, index,
                                          new DocumentReaders([new TxtDocumentReader(), new PdfDocumentReader(), new DocxDocumentReader(), new XpsDocumentReader(), _blocking]), _logger);

        return (index, service, new CollectionService(_collections, service));
    }

    // Each call gets its own thread, and none begins before all of them are ready.
    private static async Task<T[]> AtOnceAsync<T>(int count, Func<int, T> action) {
        var token = Ct;
        using var barrier = new Barrier(count);
        var tasks = Enumerable.Range(0, count)
                              .Select(number => Task.Factory.StartNew(() => {
                                  Assert.True(barrier.SignalAndWait(Limit, token));

                                  return action(number);
                              }, token, TaskCreationOptions.LongRunning, TaskScheduler.Default))
                              .ToList();

        return await WaitAsync(Task.WhenAll(tasks));
    }

    private async Task<(Guid Id, string Folder)> AddCollectionAsync(string name) {
        var folder = Directory.CreateDirectory(Path.Combine(_factory.DataDirectory, "folders", name)).FullName;

        return (await AddCollectionForAsync(name, folder), folder);
    }

    private async Task<Guid> AddCollectionForAsync(string name, string folder) {
        var collection = new Collection { Id = Guid.NewGuid(), Name = name, DirectoryPath = folder };

        await _collections.AddAsync(collection, Ct);

        return collection.Id;
    }

    private static string Write(string folder, string name, string text) {
        var path = Path.Combine(folder, name);

        File.WriteAllText(path, text);

        return path;
    }

    private static Task WaitAsync(Task task) => task.WaitAsync(Limit, Ct);

    private static Task<T> WaitAsync<T>(Task<T> task) => task.WaitAsync(Limit, Ct);

    private async Task<IndexingResult> RunAsync(Guid id, TimeSpan? limit = null) {
        Assert.Null(_service.Start(id));
        await _service.Running.WaitAsync(limit ?? Limit, Ct);

        return _service.LastResult!;
    }

    private async Task StartBlockedAsync(Guid id) {
        Assert.Null(_service.Start(id));
        await WaitAsync(_blocking.Started.Task);
    }

    private async Task<List<(Guid Id, string FilePath, DateTimeOffset FileModifiedAt, DateTimeOffset? LastIndexedAt)>> RowsAsync(Guid id) {
        return (await _documents.ListAsync(id, Ct))
              .Select(row => (row.Id, row.FilePath, row.FileModifiedAt, row.LastIndexedAt))
              .OrderBy(row => row.FilePath)
              .ToList();
    }

    private async Task<DateTimeOffset?> LastIndexedAtAsync(Guid id) => (await _collections.GetAsync(id, Ct))!.LastIndexedAt;

    private List<Entry> DiskEntries(Guid collectionId) => DiskEntries().Where(entry => entry.CollectionId == collectionId).ToList();

    // Reads what is on disk, so only committed changes are seen, and every copy of a document.
    private List<Entry> DiskEntries() {
        using var directory = FSDirectory.Open(_paths.IndexDirectory);

        if (!DirectoryReader.IndexExists(directory)) {
            return [];
        }

        using var reader = DirectoryReader.Open(directory);
        var live = MultiFields.GetLiveDocs(reader);

        return Enumerable.Range(0, reader.MaxDoc)
                         .Where(number => live is null || live.Get(number))
                         .Select(reader.Document)
                         .Select(document => new Entry(Guid.Parse(document.Get(DocumentIndex.DocumentIdField)),
                                                       Guid.Parse(document.Get(DocumentIndex.CollectionIdField)),
                                                       document.Get(DocumentIndex.FileNameField),
                                                       document.Get(DocumentIndex.TextField)))
                         .OrderBy(entry => entry.DocumentId)
                         .ToList();
    }

    private static string FindRepositoryRoot() {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "InfoPhoenix_v3.slnx"))) {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("InfoPhoenix_v3.slnx not found above the test output directory.");
    }

    private sealed record Entry(Guid DocumentId, Guid CollectionId, string FileName, string Text);

    // Holds the run inside a read until the test releases it or, unless it ignores that, cancels it.
    private sealed class BlockingReader : IDocumentReader {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // For the tests that must see a caller wait for the run: a cancel alone does not end the read.
        public bool IgnoresCancellation { get; set; }

        public string Extension => ".block";

        public int Closed { get; private set; }

        public void Close() {
            Closed++;
        }

        public async Task<string> ReadAsync(string path, CancellationToken ct = default) {
            Started.TrySetResult();
            var token = IgnoresCancellation ? CancellationToken.None : ct;
            await Release.Task.WaitAsync(token);

            return await File.ReadAllTextAsync(path, token);
        }
    }

    private sealed class CapturingLogger : ILogger<IndexingService> {
        public List<string> Problems { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                                Func<TState, Exception?, string> formatter) {
            if (logLevel >= LogLevel.Warning) {
                Problems.Add(formatter(state, exception));
            }
        }
    }
}
