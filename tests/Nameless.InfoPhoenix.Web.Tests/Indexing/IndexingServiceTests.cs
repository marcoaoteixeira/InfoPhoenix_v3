using System.Collections.Concurrent;
using System.Data.Common;
using System.IO.Compression;
using Lucene.Net.Index;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nameless.InfoPhoenix.Web.Collections;
using Nameless.InfoPhoenix.Web.Data;
using Nameless.InfoPhoenix.Web.Documents;
using Nameless.InfoPhoenix.Web.Infrastructure;
using FSDirectory = Lucene.Net.Store.FSDirectory;

namespace Nameless.InfoPhoenix.Web.Indexing;

// Everything that opens the index is created here: a second DocumentIndex (the factory's) could not open it.
public sealed partial class IndexingServiceTests : IAsyncDisposable {
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LargeLimit = TimeSpan.FromSeconds(180);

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
        _bin = new FakeRecycleBin(Directory.CreateDirectory(Path.Combine(_factory.DataDirectory, "bin")).FullName);
        _collections = _factory.Services.GetRequiredService<CollectionStore>();
        _documents = _factory.Services.GetRequiredService<DocumentStore>();
        _paths = _factory.Services.GetRequiredService<AppPaths>();
        (_index, _service, _collectionService) = Create();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync() {
        // First: a failed test can leave a read that ignores the cancel.
        _blocking.Release.TrySetResult();

        // Empties the queue too. Not the test's token: the run must end before the index closes, also when the test
        // was cancelled.
        await ((IHostedService)_service).StopAsync(CancellationToken.None).WaitAsync(Limit, CancellationToken.None);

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
        Write(folder, "tres.txt", "caqui");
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
        Assert.Equal(before.Single(row => row.FileName == "um.txt").Id, entries.Single(entry => entry.Text == "figo").DocumentId);
        Assert.Equal(before.Single(row => row.FileName == "tres.txt"), rows.Single(row => row.FileName == "tres.txt"));
    }

    [Fact]
    public async Task WhenFilesCannotBeRead_ThenTheyAreCountedAndTheOthersAreIndexed() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        var a = Write(folder, "a.txt", "abacaxi");
        Write(folder, "y.txt", "banana");
        await RunAsync(id);
        var oldA = (await RowsAsync(id)).Single(row => row.FileName == "a.txt");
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
        var copies = await CopiesAsync();
        var unlocked = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Indexed = 1, Skipped = 1, Failed = 2 }, locked);
        Assert.Equal(3, copies.Count); // none for the new file that was locked
        Assert.Equal("abacaxi"u8.ToArray(), copies[oldA.Id].Bytes);
        await AssertCopiesAsync((id, folder));
        Assert.Equal(oldA, rows.Single(row => row.FileName == "a.txt"));
        Assert.Null(rows.Single(row => row.FileName == "b.txt").LastIndexedAt);
        Assert.Equal(["abacaxi", "banana", "embauba"], entries.Select(entry => entry.Text).Order());
        // The copy and the text of each.
        Assert.All([a, b], path => Assert.Equal(2, _logger.Problems.Count(message => message.Contains(path, StringComparison.Ordinal))));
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
        await WaitAsync(_service.StopAsync(id));
        var cancelled = _service.Results[id];
        var entries = DiskEntries();
        var rows = await RowsAsync(id);
        var date = await LastIndexedAtAsync(id);
        _blocking.Release.SetResult();
        var next = await RunAsync(id);

        // assert
        Assert.Null(dateWhileRunning);
        Assert.Equal(new IndexingResult(id) { Cancelled = true, Indexed = 1 }, cancelled);
        Assert.Equal("abacaxi", Assert.Single(entries).Text);
        Assert.Equal("1.txt", Assert.Single(rows, row => row.LastIndexedAt is not null).FileName);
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
        Assert.Equal(new IndexingResult(id) { Indexed = 51 }, _service.Results[id]);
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
                      FileName = Path.GetFileName(path),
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
        Assert.Equal(new IndexingResult(id) { Indexed = 1 }, _service.Results[id]);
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
    public async Task WhenARunIsInProgress_ThenTheProgressAndTheResultAreReported() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "1.txt", "abacaxi");
        Write(folder, "2.block", "banana");
        Write(folder, "3.txt", "caqui");
        var calls = new List<(IndexingProgress? Current, IndexingResult? Ended)>();
        _service.Changed += ended => calls.Add((_service.Current, ended));
        await StartBlockedAsync(id);

        // act
        var progress = _service.Current;
        _blocking.Release.SetResult();
        await WaitAsync(_service.Running);

        // assert
        Assert.Equal(new IndexingProgress(id, Done: 1, Total: 3), progress);
        Assert.Equal(new IndexingResult(id) { Indexed = 3 }, _service.Results[id]);
        Assert.Null(calls[^1].Current);
        Assert.Equal(_service.Results[id], calls[^1].Ended);
        Assert.All(calls.SkipLast(1), call => Assert.Null(call.Ended));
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
        Assert.Equal(new IndexingResult(id) { Cancelled = true, Indexed = 2 }, _service.Results[id]);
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

    [Fact]
    public async Task WhenDeletingTheCollectionBeingIndexed_ThenItsRunStopsAndItsDocumentsGo() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var (b, folderB) = await AddCollectionAsync("b");
        var files = new[] { Write(folderA, "1.txt", "abacaxi"), Write(folderA, "2.txt", "banana") };
        Write(folderB, "tres.txt", "caqui");
        await RunAsync(a);
        await RunAsync(b);
        var entriesB = DiskEntries(b);
        var blocked = Write(folderA, "3.block", "damasco");
        var unread = Write(folderA, "4.txt", "embauba");
        var waiting = Write(folderB, "4.block", "figo");
        _blocking.IgnoresCancellation = true;
        var ended = new ConcurrentQueue<IndexingResult>();
        _service.Changed += result => {
            if (result?.CollectionId == a) {
                ended.Enqueue(result);
            }
        };
        await StartBlockedAsync(a);
        _service.Start(b);

        // act
        var change = _collectionService.DeleteAsync(a, Ct);
        Assert.False(change.IsCompleted);
        _blocking.ReleaseFile(blocked); // the file of b stays blocked: the change must not wait for that run
        await WaitAsync(change);
        var running = _service.Current?.CollectionId;

        // assert
        await WaitAsync(_blocking.ReadOf(waiting));
        Assert.Equal(b, running);
        Assert.Empty(_service.Waiting);
        Assert.False(_service.Results.ContainsKey(a));
        Assert.Equal(new IndexingResult(a) { Cancelled = true, Indexed = 1, Skipped = 2 }, Assert.Single(ended));
        Assert.Empty(DiskEntries(a));
        Assert.Empty(await RowsAsync(a));
        Assert.Equal(entriesB, DiskEntries(b));
        Assert.Null(await _collections.GetAsync(a, Ct));
        Assert.All([.. files, blocked, unread], path => Assert.True(File.Exists(path)));

        _blocking.ReleaseFile(waiting);
        await IdleAsync();
        Assert.Equal(new IndexingResult(b) { Indexed = 1, Skipped = 1 }, _service.Results[b]);
    }

    [Fact]
    public async Task WhenDeletingAWaitingCollection_ThenItNeverRunsAndItsDocumentsGo() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var (b, folderB) = await AddCollectionAsync("b");
        var file = Write(folderB, "um.txt", "abacaxi");
        await RunAsync(b);
        Write(folderA, "1.block", "banana");
        var unread = Write(folderB, "2.block", "caqui");
        await StartBlockedAsync(a);
        _service.Start(b);

        // act
        await WaitAsync(_collectionService.DeleteAsync(b, Ct));
        var waiting = _service.Waiting;
        var running = _service.Current?.CollectionId;
        _blocking.Release.SetResult();
        await IdleAsync();

        // assert
        Assert.Empty(waiting);
        Assert.Equal(a, running);
        Assert.DoesNotContain(_blocking.Reads, read => read.Path == unread);
        Assert.False(_service.Results.ContainsKey(b));
        Assert.Empty(DiskEntries(b));
        Assert.Empty(await RowsAsync(b));
        Assert.Null(await _collections.GetAsync(b, Ct));
        Assert.All([file, unread], path => Assert.True(File.Exists(path)));
    }

    [Fact]
    public async Task WhenMovingTheCollectionBeingIndexed_ThenItsRunStopsAndItsDocumentsStay() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var other = Directory.CreateDirectory(Path.Combine(_factory.DataDirectory, "folders", "other")).FullName;
        Write(folderA, "1.txt", "abacaxi");
        await RunAsync(a);
        var entries = DiskEntries();
        var date = await LastIndexedAtAsync(a);
        Write(folderA, "2.block", "banana");
        await StartBlockedAsync(a);
        var rows = await RowsAsync(a);

        // act
        await WaitAsync(_collectionService.UpdateAsync(a, "a", other, Ct));

        // assert
        Assert.Null(_service.Current);
        Assert.Empty(_service.Results);
        Assert.Equal(rows, await RowsAsync(a));
        Assert.Equal(entries, DiskEntries());
        Assert.Equal(date, await LastIndexedAtAsync(a));
        await AssertCopiesAsync((a, folderA));
    }

    [Fact]
    public async Task WhenMovingAWaitingCollection_ThenItNeverRunsAndItsDocumentsStay() {
        // arrange
        var (a, _) = await AddBlockedCollectionAsync("a");
        var (b, folderB) = await AddCollectionAsync("b");
        var other = Directory.CreateDirectory(Path.Combine(_factory.DataDirectory, "folders", "other")).FullName;
        Write(folderB, "um.txt", "abacaxi");
        await RunAsync(b);
        var rows = await RowsAsync(b);
        var entries = DiskEntries(b);
        var date = await LastIndexedAtAsync(b);
        var unread = Write(folderB, "2.block", "caqui");
        await StartBlockedAsync(a);
        _service.Start(b);

        // act
        await WaitAsync(_collectionService.UpdateAsync(b, "b", other, Ct));
        var waiting = _service.Waiting;
        _blocking.Release.SetResult();
        await IdleAsync();

        // assert
        Assert.Empty(waiting);
        Assert.DoesNotContain(_blocking.Reads, read => read.Path == unread);
        Assert.False(_service.Results.ContainsKey(b));
        Assert.Equal(rows, await RowsAsync(b));
        Assert.Equal(entries, DiskEntries(b));
        Assert.Equal(date, await LastIndexedAtAsync(b));
    }

    [Fact]
    public async Task WhenTheRunCompletesWhileItsCollectionIsMoved_ThenItsDateIsKept() {
        // arrange
        var (id, _) = await AddBlockedCollectionAsync("a");
        var other = Directory.CreateDirectory(Path.Combine(_factory.DataDirectory, "folders", "other")).FullName;
        _blocking.IgnoresCancellation = true;
        var before = DateTimeOffset.UtcNow;
        await StartBlockedAsync(id);

        // act
        var change = _collectionService.UpdateAsync(id, "a", other, Ct);
        Assert.False(change.IsCompleted);
        _blocking.Release.SetResult();
        await WaitAsync(change);

        // assert
        Assert.True(await LastIndexedAtAsync(id) >= before);
    }

    [Fact]
    public async Task WhenAMovedCollectionIsIndexed_ThenItsDocumentsAreMatchedByName() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        var other = Directory.CreateDirectory(Path.Combine(_factory.DataDirectory, "folders", "other")).FullName;
        var same = Write(folder, "same.txt", "abacaxi");
        Write(folder, "changed.txt", "banana");
        var gone = Write(folder, "gone.txt", "caqui");
        await RunAsync(id);
        var rows = await RowsAsync(id); // changed, gone, same
        var entries = DiskEntries();
        var date = await LastIndexedAtAsync(id);
        var sentinel = await ReplaceCopyAsync(rows[2].Id);
        File.Copy(same, Path.Combine(other, "same.txt")); // keeps the date
        File.SetLastWriteTimeUtc(Write(other, "changed.txt", "damasco"), new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc));
        Write(other, "new.txt", "embauba");
        var search = new SearchService(_index, _documents);
        var before = await search.ReadAsync(rows[1].Id, "caqui");

        // act
        await WaitAsync(_collectionService.UpdateAsync(id, "a", other, Ct));
        var moved = await search.ReadAsync(rows[1].Id, "caqui");
        var rowsMoved = await RowsAsync(id);
        var entriesMoved = DiskEntries();
        var copiesMoved = await CopiesAsync();
        var dateMoved = await LastIndexedAtAsync(id);
        Directory.Move(other, other + "-away");
        var unavailable = await RunAsync(id);
        var copiesUnavailable = await CopiesAsync();
        Directory.Move(other + "-away", other);
        var result = await RunAsync(id);

        // assert
        Assert.Equal((gone, OriginalFileStatus.Unchanged),
                     (before!.FilePath, OriginalFile.GetStatus(before.FilePath, before.File.FileModifiedAt)));
        Assert.Equal((Path.Combine(other, "gone.txt"), OriginalFileStatus.Missing),
                     (moved!.FilePath, OriginalFile.GetStatus(moved.FilePath, moved.File.FileModifiedAt)));
        Assert.Equal(rows, rowsMoved);
        Assert.Equal(entries, entriesMoved);
        Assert.Equal(date, dateMoved);
        Assert.Equal(new IndexingResult(id) { Error = IndexingError.FolderUnavailable }, unavailable);
        Assert.Equal(3, copiesMoved.Count);
        Assert.Equal(copiesMoved.Keys.Order(), copiesUnavailable.Keys.Order());
        Assert.Equal(new IndexingResult(id) { Indexed = 2, Skipped = 1, Removed = 1 }, result);
        var after = await RowsAsync(id); // changed, new, same
        var copies = await CopiesAsync();
        Assert.Equal((rows[0].Id, rows[2].Id), (after[0].Id, after[2].Id));
        Assert.Equal(after.Select(row => row.Id).Order(), copies.Keys.Order());
        Assert.Equal("damasco"u8.ToArray(), copies[rows[0].Id].Bytes);
        Assert.Equal("embauba"u8.ToArray(), copies[after[1].Id].Bytes);
        Assert.Equal(sentinel, copies[rows[2].Id].Bytes);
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
        Assert.Equal(new IndexingResult(b) { Indexed = 1 }, _service.Results[b]);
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
    public async Task WhenAFileChanges_ThenOnlyItsCopyIsReplaced() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        var changed = Write(folder, "um.txt", "abacaxi");
        Write(folder, "vazio.txt", string.Empty);
        await RunAsync(id);
        await AssertCopiesAsync((id, folder));
        var rows = await RowsAsync(id);
        var (um, vazio) = (rows[0].Id, rows[1].Id);
        var sentinel = await ReplaceCopyAsync(vazio);
        Write(folder, "um.txt", "figo");
        File.SetLastWriteTimeUtc(changed, new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc));

        // act
        var result = await RunAsync(id);
        var copies = await CopiesAsync();
        await ReplaceCopyAsync(um);
        var again = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Indexed = 1, Skipped = 1 }, result);
        Assert.Equal(new[] { um, vazio }.Order(), copies.Keys.Order());
        Assert.Equal("figo"u8.ToArray(), copies[um].Bytes);
        Assert.Equal(File.GetLastWriteTimeUtc(changed), copies[um].FileModifiedAt);
        Assert.Equal(sentinel, copies[vazio].Bytes);
        Assert.Equal(new IndexingResult(id) { Skipped = 2 }, again);
        Assert.All((await CopiesAsync()).Values, copy => Assert.Equal(sentinel, copy.Bytes));
    }

    [Fact]
    public async Task WhenTheTextCannotBeRead_ThenTheFileIsStillStoredOnce() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "1.pdf", "not a pdf");

        // act
        var first = await RunAsync(id);
        await AssertCopiesAsync((id, folder));
        var sentinel = await ReplaceCopyAsync((await RowsAsync(id))[0].Id);
        var second = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Failed = 1 }, first);
        Assert.Equal(new IndexingResult(id) { Failed = 1 }, second);
        Assert.Equal(sentinel, Assert.Single(await CopiesAsync()).Value.Bytes);
    }

    // Also the documents indexed before the copies existed.
    [Fact]
    public async Task WhenCopiesAreMissing_ThenTheNextRunOnlyStoresThem() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "um.block", "abacaxi");
        Write(folder, "dois.block", "banana");
        _blocking.Release.SetResult();
        await RunAsync(id);
        var rows = await RowsAsync(id);
        var entries = DiskEntries();

        await using (var db = await DbAsync()) {
            await db.RawDocuments.ExecuteDeleteAsync(Ct);
        }

        // act
        var result = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Skipped = 2 }, result);
        Assert.Equal(2, _blocking.Reads.Count); // only those of the first run
        Assert.Equal(rows, await RowsAsync(id));
        Assert.Equal(entries, DiskEntries());
        await AssertCopiesAsync((id, folder));
    }

    [Fact]
    public async Task WhenAFileOrACollectionGoes_ThenOnlyItsCopiesGo() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var (b, folderB) = await AddCollectionAsync("b");
        var kept = Write(folderA, "um.txt", "abacaxi");
        var removed = Write(folderA, "dois.txt", "banana");
        var other = Write(folderB, "tres.txt", "caqui");
        await RunAsync(a);
        await RunAsync(b);
        File.Delete(removed);

        // act & assert
        await RunAsync(a);
        await AssertCopiesAsync((a, folderA), (b, folderB));
        Assert.Equal(2, (await CopiesAsync()).Count);

        await WaitAsync(_collectionService.DeleteAsync(a, Ct));
        await AssertCopiesAsync((b, folderB));
        Assert.True(File.Exists(kept));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public async Task WhenAFileIsHeldOpenAsByWord_ThenItIsStored() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        var path = Write(folder, "um.txt", "abacaxi");
        IndexingResult result;

        // act
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) {
            result = await RunAsync(id);
        }

        // assert
        Assert.Equal(new IndexingResult(id) { Indexed = 1 }, result);
        await AssertCopiesAsync((id, folder));
    }

    [Fact]
    public async Task WhenAFileIsTooLargeForTheDatabase_ThenItFailsAndTheRunGoesOn() {
        // arrange
        const int limit = 200_000;
        var (id, folder) = await AddCollectionAsync("a");
        var large = Write(folder, "1.txt", "abacaxi"); // listed before the others
        await RunAsync(id);
        var old = Assert.Single(await CopiesAsync());
        WriteRandom(large, 300_000);
        Write(folder, "2.txt", "banana");
        Write(folder, "3.txt", "caqui");
        UseDatabase(connection => SQLitePCL.raw.sqlite3_limit(connection.Handle, SQLitePCL.raw.SQLITE_LIMIT_LENGTH, limit));

        // act
        var result = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Indexed = 2, Failed = 1 }, result);
        Assert.Contains(large, Assert.Single(_logger.Problems), StringComparison.Ordinal);
        Assert.Equal(3, DiskEntries().Count); // its text is still searched
        Assert.All(await RowsAsync(id), row => Assert.NotNull(row.LastIndexedAt));
        var copies = await CopiesAsync();
        Assert.Equal(3, copies.Count);
        Assert.Equal(old.Value.FileModifiedAt, copies[old.Key].FileModifiedAt);
        Assert.Equal("abacaxi"u8.ToArray(), copies[old.Key].Bytes);
        Assert.Equal(["abacaxi", "banana", "caqui"], copies.Values.Select(copy => System.Text.Encoding.UTF8.GetString(copy.Bytes)).Order());
    }

    [Fact]
    public async Task WhenTheDiskIsFull_ThenTheRunFailsAndTheOldCopyStays() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        var path = Write(folder, "um.txt", "abacaxi");
        await RunAsync(id);
        var rows = await RowsAsync(id);
        var date = await LastIndexedAtAsync(id);
        WriteRandom(path, 100_000);
        UseDatabase(connection => {
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA max_page_count = 1"; // no more than it has
            command.ExecuteNonQuery();
        });

        // act
        var result = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Error = IndexingError.Unexpected }, result);
        Assert.Equal("abacaxi"u8.ToArray(), Assert.Single(await CopiesAsync()).Value.Bytes);
        Assert.Equal(rows, await RowsAsync(id));
        Assert.Equal(date, await LastIndexedAtAsync(id));

        UseDatabase(_ => { });
        Assert.Equal(new IndexingResult(id) { Indexed = 1 }, await RunAsync(id));
        await AssertCopiesAsync((id, folder));
    }

    [Fact]
    public async Task WhenARunThatStoresCopiesIsStopped_ThenTheNextOneCompletesThem() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "1.txt", "abacaxi");
        Write(folder, "3.txt", "caqui");
        await RunAsync(id);

        await using (var db = await DbAsync()) {
            await db.RawDocuments.ExecuteDeleteAsync(Ct);
        }

        Write(folder, "2.block", "banana");
        await StartBlockedAsync(id);

        // act
        await WaitAsync(_service.StopAsync(id));
        var stopped = _service.Results[id];
        var rows = await RowsAsync(id);
        var copies = await CopiesAsync();
        _blocking.Release.SetResult();
        var next = await RunAsync(id);

        // assert
        Assert.Equal(new IndexingResult(id) { Cancelled = true, Skipped = 1 }, stopped);
        Assert.Equal(rows.Take(2).Select(row => row.Id).Order(), copies.Keys.Order()); // 1.txt and 2.block
        Assert.Equal(new IndexingResult(id) { Indexed = 1, Skipped = 2 }, next);
        Assert.Equal(rows.Select(row => row.Id), (await RowsAsync(id)).Select(row => row.Id));
        await AssertCopiesAsync((id, folder));
    }

    [Fact]
    public async Task WhenDismissingAResult_ThenOnlyThatOneIsForgotten() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var (b, _) = await AddCollectionAsync("b");
        Write(folderA, "um.txt", "abacaxi");
        await RunAsync(a);
        await RunAsync(b);

        // act
        _service.Dismiss(a);

        // assert
        Assert.Equal([b], _service.Results.Keys);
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
        Assert.Empty(_service.Results);
    }

    [Fact]
    public async Task WhenDeletingAnotherCollection_ThenTheResultsOfTheOthersAreKept() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var (b, _) = await AddCollectionAsync("b");
        Write(folderA, "um.txt", "abacaxi");
        await RunAsync(a);

        // act
        await WaitAsync(_collectionService.DeleteAsync(b, Ct));

        // assert
        Assert.Equal(new IndexingResult(a) { Indexed = 1 }, _service.Results[a]);
    }

    [Fact]
    public async Task WhenSeveralCollectionsAreStartedAtOnce_ThenEachRunsOnceAndEndsWithItsOwnDocuments() {
        // arrange
        var collections = new List<(Guid Id, string Folder, List<string> Texts)>();

        foreach (var (name, count) in new[] { ("a", 3), ("b", 5), ("c", 8), ("d", 13) }) {
            var (id, folder) = await AddCollectionAsync(name);
            var texts = Enumerable.Range(0, count).Select(number => $"{name}palavra{number:00}").ToList();

            // The same file names in every folder. No file blocks: starts meet the ends of runs.
            foreach (var (text, number) in texts.Select((text, number) => (text, number))) {
                Write(folder, $"{number:00}.txt", text);
            }

            collections.Add((id, folder, texts));
        }

        var ended = new ConcurrentQueue<IndexingResult>();
        var all = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _service.Changed += result => {
            if (result is not null) {
                ended.Enqueue(result);

                if (ended.Count == collections.Count) {
                    all.TrySetResult();
                }
            }
        };

        // act
        await AtOnceAsync(collections.Count, number => {
            _service.Start(collections[number].Id);

            return true;
        });
        await WaitAsync(all.Task); // two of these calls can cross, so the queue may be empty before the last one
        await IdleAsync();

        // assert
        Assert.Null(_service.Current);
        Assert.Empty(_service.Waiting);
        Assert.Equal(collections.Select(collection => new IndexingResult(collection.Id) { Indexed = collection.Texts.Count })
                                .OrderBy(result => result.CollectionId),
                     ended.OrderBy(result => result.CollectionId));

        foreach (var (id, folder, texts) in collections) {
            var rows = await RowsAsync(id);
            var entries = DiskEntries(id);
            Assert.Equal(Directory.GetFiles(folder).Select(Path.GetFileName).Order(), rows.Select(row => row.FileName).Order());
            Assert.Equal(rows.Select(row => row.Id).Order(), entries.Select(entry => entry.DocumentId).Order());
            Assert.Equal(texts.Order(), entries.Select(entry => entry.Text).Order());
        }

        Assert.Equal(collections.Sum(collection => collection.Texts.Count), DiskEntries().Count);
    }

    [Fact]
    public async Task WhenCollectionsAreStartedDuringARun_ThenTheyRunInThatOrder() {
        // arrange
        var (a, fileA) = await AddBlockedCollectionAsync("a");
        var (b, fileB) = await AddBlockedCollectionAsync("b");
        var (c, fileC) = await AddBlockedCollectionAsync("c");
        var (d, fileD) = await AddBlockedCollectionAsync("d");
        _service.Start(a, b, c);
        await WaitAsync(_blocking.ReadOf(fileA));

        // act
        _service.Start(d);
        var running = _service.Current?.CollectionId;
        var waiting = _service.Waiting;
        _blocking.Release.SetResult();
        await IdleAsync();

        // assert
        Assert.Equal(a, running);
        Assert.Equal([b, c, d], waiting);
        Assert.Equal([fileA, fileB, fileC, fileD], _blocking.Reads.Select(read => read.Path));
        Assert.Null(_service.Current);
        Assert.Empty(_service.Waiting);
        Assert.All([a, b, c, d], id => Assert.Equal(new IndexingResult(id) { Indexed = 1 }, _service.Results[id]));
    }

    [Fact]
    public async Task WhenACollectionIsStartedAgainWhileItRunsOrWaits_ThenItRunsOnce() {
        // arrange
        var (a, fileA) = await AddBlockedCollectionAsync("a");
        var (b, fileB) = await AddBlockedCollectionAsync("b");
        var (e, fileE) = await AddBlockedCollectionAsync("e");
        _service.Start(a, b);
        await WaitAsync(_blocking.ReadOf(fileA));

        // act
        _service.Start(a);
        _service.Start(b);
        _service.Start(e, e);
        var waiting = _service.Waiting;
        _blocking.Release.SetResult();
        await IdleAsync();

        // assert
        Assert.Equal([b, e], waiting);
        Assert.Equal([fileA, fileB, fileE], _blocking.Reads.Select(read => read.Path));
    }

    [Fact]
    public async Task WhenTheRunningOneIsStopped_ThenItKeepsWhatItReadAndTheNextOneRuns() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        Write(folderA, "1.txt", "abacaxi");
        var blocked = Write(folderA, "2.block", "banana");
        var (b, fileB) = await AddBlockedCollectionAsync("b");
        _service.Start(a, b);
        await WaitAsync(_blocking.ReadOf(blocked));

        // act
        await WaitAsync(_service.StopAsync(a));
        await WaitAsync(_blocking.ReadOf(fileB));
        var running = _service.Current?.CollectionId;
        var stopping = _service.IsStopping;
        _blocking.ReleaseFile(fileB);
        await IdleAsync();

        // assert
        Assert.Equal(b, running);
        Assert.False(stopping);
        Assert.Equal(new IndexingResult(a) { Cancelled = true, Indexed = 1 }, _service.Results[a]);
        Assert.Equal("abacaxi", Assert.Single(DiskEntries(a)).Text);
        Assert.Null(await LastIndexedAtAsync(a));
        Assert.Equal(new IndexingResult(b) { Indexed = 1 }, _service.Results[b]);
        Assert.NotNull(await LastIndexedAtAsync(b));
    }

    [Fact]
    public async Task WhenAWaitingOneIsStopped_ThenItNeverRunsAndTheOthersDo() {
        // arrange
        var (a, fileA) = await AddBlockedCollectionAsync("a");
        var (b, _) = await AddBlockedCollectionAsync("b");
        var (c, fileC) = await AddBlockedCollectionAsync("c");
        _service.Start(a, b, c);
        await WaitAsync(_blocking.ReadOf(fileA));

        // act
        var stop = _service.StopAsync(b);
        var stopped = stop.IsCompleted;
        var waiting = _service.Waiting;
        var stopping = _service.IsStopping;
        _blocking.Release.SetResult();
        await IdleAsync();

        // assert
        Assert.True(stopped);
        Assert.False(stopping);
        Assert.Equal([c], waiting);
        Assert.Equal([fileA, fileC], _blocking.Reads.Select(read => read.Path));
        Assert.Equal(new[] { a, c }.Order(), _service.Results.Keys.Order());
    }

    [Fact]
    public async Task WhenAnIdleOrFinishedOneIsStopped_ThenNothingChanges() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var (b, _) = await AddCollectionAsync("b");
        Write(folderA, "um.txt", "abacaxi");
        await RunAsync(a);
        var running = _service.Running;

        // act
        await WaitAsync(_service.StopAsync(a));
        await WaitAsync(_service.StopAsync(b));

        // assert
        Assert.Same(running, _service.Running);
        Assert.Null(_service.Current);
        Assert.Empty(_service.Waiting);
        Assert.Equal(new IndexingResult(a) { Indexed = 1 }, Assert.Single(_service.Results).Value);
    }

    [Fact]
    public async Task WhenAFolderInTheMiddleIsGone_ThenTheOthersRunAndEachHasItsResult() {
        // arrange
        var (a, fileA) = await AddBlockedCollectionAsync("a");
        var (b, folderB) = await AddCollectionAsync("b");
        var (c, _) = await AddBlockedCollectionAsync("c");
        Directory.Delete(folderB);
        _blocking.ReleaseFile(fileA);
        _blocking.Release.SetResult();
        _service.Start(a, b, c);
        await IdleAsync();

        // act
        var results = _service.Results;

        // assert
        Assert.Equal(3, results.Count);
        Assert.Equal(new IndexingResult(a) { Indexed = 1 }, results[a]);
        Assert.Equal(new IndexingResult(b) { Error = IndexingError.FolderUnavailable }, results[b]);
        Assert.Equal(new IndexingResult(c) { Indexed = 1 }, results[c]);
    }

    [Fact]
    public async Task WhenACollectionIsStartedAgain_ThenOnlyItsResultGoes() {
        // arrange
        var (a, folderA) = await AddCollectionAsync("a");
        var (b, _) = await AddCollectionAsync("b");
        await RunAsync(a);
        await RunAsync(b);
        var blocked = Write(folderA, "1.block", "abacaxi");

        // act
        _service.Start(a);
        var results = _service.Results;
        await WaitAsync(_blocking.ReadOf(blocked));

        // assert
        Assert.Equal([b], results.Keys);
    }

    // What the page sees when it hears of the end of a run, and what it can do from there.
    [Fact]
    public async Task WhenARunEnds_ThenTheNextOneIsAlreadyTheCurrentOne() {
        // arrange
        var (a, fileA) = await AddBlockedCollectionAsync("a");
        var (b, _) = await AddBlockedCollectionAsync("b");
        var (c, fileC) = await AddBlockedCollectionAsync("c");
        var seen = new TaskCompletionSource<(Guid? Current, bool HasResult, Task Stop)>();
        _service.Changed += ended => {
            if (ended?.CollectionId == a) {
                seen.TrySetResult((_service.Current?.CollectionId, _service.Results.ContainsKey(a), _service.StopAsync(b)));
            }
        };

        // act
        _blocking.ReleaseFile(fileA);
        _blocking.ReleaseFile(fileC); // b stays in its read until it is stopped
        _service.Start(a, b, c);
        var (current, hasResult, stop) = await WaitAsync(seen.Task);
        await WaitAsync(stop);
        await IdleAsync();

        // assert
        Assert.Equal(b, current);
        Assert.True(hasResult);
        Assert.Equal(new IndexingResult(b) { Cancelled = true }, _service.Results[b]);
        Assert.Equal(new IndexingResult(c) { Indexed = 1 }, _service.Results[c]);
    }

    // Word is one for all runs: closing it must never happen under the next one.
    [Fact]
    public async Task WhenTheNextRunReads_ThenTheReadersOfThePreviousOneAreClosed() {
        // arrange
        var (a, _) = await AddBlockedCollectionAsync("a");
        var (b, _) = await AddBlockedCollectionAsync("b");
        _blocking.Release.SetResult();

        // act
        _service.Start(a, b);
        await IdleAsync();

        // assert
        Assert.Equal([0, 1], _blocking.Reads.Select(read => read.Closed));
        Assert.Equal(2, _blocking.Closed);
    }

    [Fact]
    public async Task WhenTheWebStopsWithOthersWaiting_ThenNoneOfThemStarts() {
        // arrange
        var (a, fileA) = await AddBlockedCollectionAsync("a");
        var (b, _) = await AddBlockedCollectionAsync("b");
        var (c, _) = await AddBlockedCollectionAsync("c");
        _service.Start(a, b, c);
        await WaitAsync(_blocking.ReadOf(fileA));

        // act
        await WaitAsync(((IHostedService)_service).StopAsync(Ct));

        // assert
        Assert.Null(_service.Current);
        Assert.Empty(_service.Waiting);
        Assert.Equal([fileA], _blocking.Reads.Select(read => read.Path));
        Assert.Equal(new IndexingResult(a) { Cancelled = true }, Assert.Single(_service.Results).Value);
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

    private (DocumentIndex, IndexingService, CollectionService) Create(DocumentStore? documents = null) {
        var index = new DocumentIndex(_paths);
        var readers = new DocumentReaders([new TxtDocumentReader(), new PdfDocumentReader(), new DocxDocumentReader(), new XpsDocumentReader(), _blocking]);
        _recreation = new DocumentRecreation(_collections, documents ?? _documents, readers, _bin,
                                             NullLogger<DocumentRecreation>.Instance);
        var service = new IndexingService(_collections, documents ?? _documents, index, readers, _recreation, _logger);

        return (index, service, new CollectionService(_collections, service));
    }

    // The next runs save through connections set up by this.
    private void UseDatabase(Action<SqliteConnection> setUp) {
        _index.Dispose();
        (_index, _service, _collectionService) = Create(new DocumentStore(new DbFactory(_paths.DatabasePath, setUp)));
    }

    private Task<InfoPhoenixDbContext> DbAsync() {
        return _factory.Services.GetRequiredService<IDbContextFactory<InfoPhoenixDbContext>>().CreateDbContextAsync(Ct);
    }

    // From the table of the copies alone: a join would hide one without a document.
    private async Task<Dictionary<Guid, (DateTimeOffset FileModifiedAt, byte[] Bytes)>> CopiesAsync() {
        await using var db = await DbAsync();

        return (await db.RawDocuments.AsNoTracking().ToListAsync(Ct))
              .ToDictionary(copy => copy.DocumentId, copy => (copy.FileModifiedAt, Decompress(copy.Content)));
    }

    // Exactly one copy for each file of these collections, equal to it.
    private async Task AssertCopiesAsync(params (Guid Id, string Folder)[] collections) {
        var copies = await CopiesAsync();
        var files = new Dictionary<Guid, string>();

        foreach (var (id, folder) in collections) {
            foreach (var row in await RowsAsync(id)) {
                files.Add(row.Id, Path.Combine(folder, row.FileName));
            }
        }

        Assert.Equal(files.Keys.Order(), copies.Keys.Order());
        Assert.All(files, file => {
            Assert.Equal(File.ReadAllBytes(file.Value), copies[file.Key].Bytes);
            Assert.Equal(File.GetLastWriteTimeUtc(file.Value), copies[file.Key].FileModifiedAt);
        });
    }

    // A copy that no run would make, with the same date: it remains only if the document is not copied again.
    private async Task<byte[]> ReplaceCopyAsync(Guid documentId) {
        var bytes = "sentinela"u8.ToArray();
        var date = (await CopiesAsync())[documentId].FileModifiedAt;
        using var content = new MemoryStream();

        using (var compressed = new GZipStream(content, CompressionMode.Compress, leaveOpen: true)) {
            compressed.Write(bytes);
        }

        await _documents.SaveCopyAsync(new RawDocumentFile { DocumentId = documentId, FileModifiedAt = date, Content = content.ToArray() }, Ct);

        return bytes;
    }

    private static byte[] Decompress(byte[] content) {
        using var compressed = new GZipStream(new MemoryStream(content), CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        compressed.CopyTo(bytes);

        return bytes.ToArray();
    }

    // Bytes that do not compress.
    private static void WriteRandom(string path, int length) {
        var bytes = new byte[length];
        new Random(1).NextBytes(bytes);
        File.WriteAllBytes(path, bytes);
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

    // With one file that holds the run until it is released.
    private async Task<(Guid Id, string File)> AddBlockedCollectionAsync(string name) {
        var (id, folder) = await AddCollectionAsync(name);

        return (id, Write(folder, "1.block", name));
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
        _service.Start(id);
        await IdleAsync(limit);

        return _service.Results[id];
    }

    private async Task StartBlockedAsync(Guid id) {
        _service.Start(id);
        await WaitAsync(_blocking.Started.Task);
    }

    // Until the queue is empty and the last run has ended, its handlers included.
    private async Task IdleAsync(TimeSpan? limit = null) {
        while (_service.Current is not null) {
            await _service.Running.WaitAsync(limit ?? Limit, Ct);
        }

        await _service.Running.WaitAsync(limit ?? Limit, Ct);
    }

    private async Task<List<(Guid Id, string FileName, DateTimeOffset FileModifiedAt, DateTimeOffset? LastIndexedAt)>> RowsAsync(Guid id) {
        return (await _documents.ListAsync(id, Ct))
              .Select(row => (row.Id, row.FileName, row.FileModifiedAt, row.LastIndexedAt))
              .OrderBy(row => row.FileName)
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

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "InfoPhoenix.slnx"))) {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("InfoPhoenix.slnx not found above the test output directory.");
    }

    private sealed record Entry(Guid DocumentId, Guid CollectionId, string FileName, string Text);

    private sealed class DbFactory(string databasePath, Action<SqliteConnection> setUp)
        : DbConnectionInterceptor, IDbContextFactory<InfoPhoenixDbContext> {
        public InfoPhoenixDbContext CreateDbContext() {
            return new InfoPhoenixDbContext(new DbContextOptionsBuilder<InfoPhoenixDbContext>()
                                            .UseSqlite($"Data Source={databasePath};Pooling=False")
                                            .AddInterceptors(this)
                                            .Options);
        }

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) {
            setUp((SqliteConnection)connection);
        }

        public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
                                                   CancellationToken cancellationToken = default) {
            setUp((SqliteConnection)connection);

            return Task.CompletedTask;
        }
    }

    // Holds the run inside a read until the test releases it or, unless it ignores that, cancels it.
    private sealed class BlockingReader : IDocumentReader {
        private readonly ConcurrentDictionary<string, TaskCompletionSource> _asked = new();
        private readonly ConcurrentDictionary<string, TaskCompletionSource> _released = new();

        // The first read of any file.
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // Ends every read, also the later ones.
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // Every read in order, with the number of times the readers had been closed by then.
        public ConcurrentQueue<(string Path, int Closed)> Reads { get; } = new();

        public Task ReadOf(string path) => Signal(_asked, path).Task;

        public void ReleaseFile(string path) => Signal(_released, path).TrySetResult();

        // For the tests that must see a caller wait for the run: a cancel alone does not end the read.
        public bool IgnoresCancellation { get; set; }

        public string Extension => ".block";

        public int Closed { get; private set; }

        public void Close() {
            Closed++;
        }

        public async Task<string> ReadAsync(string path, CancellationToken ct = default) {
            Reads.Enqueue((path, Closed));
            Started.TrySetResult();
            Signal(_asked, path).TrySetResult();
            var token = IgnoresCancellation ? CancellationToken.None : ct;
            await Task.WhenAny(Release.Task, Signal(_released, path).Task).WaitAsync(token);

            return await File.ReadAllTextAsync(path, token);
        }

        private static TaskCompletionSource Signal(ConcurrentDictionary<string, TaskCompletionSource> signals, string path) {
            return signals.GetOrAdd(path, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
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
