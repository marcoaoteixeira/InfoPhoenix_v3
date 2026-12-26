using Microsoft.Extensions.Hosting;
using Nameless.InfoPhoenix.Web.Documents;

namespace Nameless.InfoPhoenix.Web.Indexing;

// "Recriar documentos". The Recycle Bin is a folder of the test: nothing here reaches the real one.
public sealed partial class IndexingServiceTests {
    private readonly FakeRecycleBin _bin;
    private DocumentRecreation _recreation = null!;

    [Fact]
    public async Task WhenRecreating_ThenTheFolderHasTheStoredFilesAgain() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        var (other, otherFolder) = await AddCollectionAsync("b");
        var changed = Write(folder, "um.txt", "abacaxi");
        var missing = Write(folder, "dois.txt", "banana");
        var readOnly = Write(folder, "tres.txt", "caqui");
        var renamed = Write(folder, "Relatório.txt", "damasco");
        Write(folder, "vazio.txt", "");
        Write(otherFolder, "um.txt", "embauba");
        await RunAsync(id);
        await RunAsync(other);
        var rows = await RowsAsync(id);
        var copies = await CopiesAsync();
        File.WriteAllText(changed, "figo");
        File.Delete(missing);
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);
        File.Move(renamed, Path.Combine(folder, "relatório.txt"));
        string[] untouched = [
            Write(folder, "arquivo.zip", "goiaba"),
            Write(folder, "~$um.txt", "left by Office"),
            Write(Directory.CreateDirectory(Path.Combine(folder, "sub")).FullName, "um.txt", "ingá")
        ];
        var extra = Write(folder, "novo.txt", "jaca");
        var preview = await PreviewAsync(id);

        // act
        var result = await RecreateAsync(id, preview);

        // assert
        Assert.Equal(new RecreationPreview(folder, ToDelete: 5, WithoutCopy: 1, Changed: 1, UsesRecycleBin: true), preview);
        Assert.Equal(new IndexingResult(id) { Recreation = new RecreationResult(5) }, result);
        await AssertCopiesAsync((id, folder), (other, otherFolder));
        Assert.Equal(rows, await RowsAsync(id));
        Assert.Equal(copies.Keys.Order(), (await CopiesAsync()).Keys.Order());
        Assert.All(untouched, path => Assert.True(File.Exists(path)));
        Assert.False(File.Exists(extra));
        Assert.Empty(TemporaryFiles(folder));
        Assert.Equal([extra, Path.Combine(folder, "relatório.txt"), readOnly, changed, Path.Combine(folder, "vazio.txt")],
                     _bin.Deleted.Select(call => call.Path).Order(StringComparer.OrdinalIgnoreCase));
        Assert.All(_bin.Deleted, call => Assert.False(call.AllowForGood));
        Assert.Equal(new IndexingResult(id) { Skipped = 5, Unsupported = 1 }, await RunAsync(id));
        Assert.Equal(rows, await RowsAsync(id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenTheFolderIsGoneOrEmpty_ThenItGetsAllTheDocuments(bool gone) {
        // arrange
        var (id, folder) = await AddRecreatableAsync();
        Directory.Delete(folder, recursive: true);

        if (!gone) {
            Directory.CreateDirectory(folder);
        }

        var preview = await PreviewAsync(id);

        // act
        var result = await RecreateAsync(id, preview);

        // assert
        Assert.Equal(new RecreationPreview(folder, 0, 0, 0, UsesRecycleBin: true), preview);
        Assert.Equal(new RecreationResult(3), result.Recreation);
        await AssertCopiesAsync((id, folder));
    }

    [Fact]
    public async Task WhenPreviewing_ThenTheNumbersAreOfTheFolderAndNothingChanges() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "um.txt", "abacaxi");
        Write(folder, "dois.txt", "banana");
        Write(folder, "tres.txt", "caqui");
        var gone = Write(folder, "quatro.txt", "damasco");
        Write(folder, "corrompido.pdf", "not a PDF"); // no text, but its copy is current
        await RunAsync(id);
        // The row has the date of the file; only the copy is older.
        var row = (await RowsAsync(id)).Single(item => item.FileName == "um.txt");
        var copy = (await _documents.FindCopyAsync(row.Id, Ct))!;
        copy.FileModifiedAt = copy.FileModifiedAt.AddDays(-1);
        await _documents.SaveCopyAsync(copy, Ct);
        File.Delete(gone);
        Write(folder, "novo.txt", "embauba");
        Write(folder, "outro.txt", "figo");
        Write(folder, "arquivo.zip", "goiaba");
        Write(folder, "~$um.txt", "left by Office");
        Write(folder, TemporaryName(row.Id), "left by a run");
        Write(Directory.CreateDirectory(Path.Combine(folder, "sub")).FullName, "cinco.txt", "ingá");
        var before = Snapshot(folder);

        // act
        var preview = await PreviewAsync(id);
        var after = Snapshot(folder);
        Directory.Move(folder, folder + "-moved");
        var missing = await PreviewAsync(id);

        // assert
        Assert.Equal(new RecreationPreview(folder, ToDelete: 6, WithoutCopy: 2, Changed: 1, UsesRecycleBin: true), preview);
        Assert.Equal(before, after);
        Assert.Equal(new RecreationPreview(folder, 0, 0, 0, UsesRecycleBin: true), missing);
        Assert.False(Directory.Exists(folder));
        Assert.Empty(_bin.Deleted);
    }

    // One of the two files that the preview asks about: the largest, or the one with the longest name.
    [Theory]
    [InlineData("grande.txt")]
    [InlineData("um-nome-bem-mais-comprido.txt")]
    public async Task WhenTheRecycleBinRefusesAFile_ThenTheyAreDeletedForGood(string refused) {
        // arrange
        var (id, folder) = await AddRecreatableAsync();
        Write(folder, "grande.txt", new string('x', 10_000));
        Write(folder, "um-nome-bem-mais-comprido.txt", "x");
        _bin.Accepted = path => Path.GetFileName(path) != refused;
        var preview = await PreviewAsync(id);

        // act
        await RecreateAsync(id, preview);

        // assert
        Assert.False(preview.UsesRecycleBin);
        Assert.Equal(5, _bin.Deleted.Count); // the two without a copy too
        Assert.All(_bin.Deleted, call => Assert.True(call.AllowForGood));
    }

    [Theory]
    [InlineData("WithoutCopy", RecreationError.NotIndexed, null)]
    [InlineData("NoDocuments", RecreationError.NotIndexed, null)]
    [InlineData("DamagedCopy", RecreationError.CopyUnusable, "tres.txt")]
    [InlineData("BlockedTemporary", RecreationError.NotWritten, "tres.txt")]
    [InlineData("OpenDocument", RecreationError.FileInUse, "um.txt")]
    [InlineData("OpenFileWithoutCopy", RecreationError.FileInUse, "extra.txt")]
    [InlineData(@"..\a.txt", RecreationError.CopyUnusable, @"..\a.txt")]
    [InlineData("a.txt:b", RecreationError.CopyUnusable, "a.txt:b")]
    [InlineData("a.exe", RecreationError.CopyUnusable, "a.exe")]
    public async Task WhenTheFilesCannotBeReplaced_ThenNothingIsDeleted(string problem, RecreationError error, string? fileName) {
        // arrange
        var (id, folder) = await AddRecreatableAsync();
        var extra = Write(folder, "extra.txt", "damasco");
        File.SetAttributes(extra, FileAttributes.ReadOnly);
        // Ordered by name: "dois", "tres", "um".
        var rows = await RowsAsync(id);
        var second = (await _documents.ListAsync(id, Ct)).Single(row => row.FileName == "tres.txt");
        FileStream? open = null;

        switch (problem) {
            case "WithoutCopy":
                await using (var db = await DbAsync()) {
                    db.RawDocuments.Remove((await _documents.FindCopyAsync(second.Id, Ct))!);
                    await db.SaveChangesAsync(Ct);
                }

                break;
            case "NoDocuments":
                await _documents.RemoveAsync(rows.Select(row => row.Id), Ct);

                break;
            case "DamagedCopy":
                var copy = (await _documents.FindCopyAsync(second.Id, Ct))!;
                copy.Content = "not GZip"u8.ToArray();
                await _documents.SaveCopyAsync(copy, Ct);

                break;
            case "BlockedTemporary": // stands for a full disk or no permission
                Directory.CreateDirectory(Path.Combine(folder, TemporaryName(second.Id)));

                break;
            case "OpenDocument" or "OpenFileWithoutCopy": // as Word does
                open = new FileStream(Path.Combine(folder, fileName!), FileMode.Open, FileAccess.Read, FileShare.Read);

                break;
            default:
                second.FileName = problem;
                await _documents.UpdateAsync([second], Ct);

                break;
        }

        var before = Snapshot(_factory.DataDirectory, "folders");
        var preview = await PreviewAsync(id);

        // act
        var result = await RecreateAsync(id, preview);
        var after = Snapshot(_factory.DataDirectory, "folders");
        open?.Dispose();
        File.SetAttributes(extra, FileAttributes.Normal);

        // assert
        Assert.Equal(new RecreationResult(0) { Error = error, FileName = fileName }, result.Recreation);
        Assert.Equal(before, after);
        Assert.Empty(_bin.Deleted);
    }

    [Theory]
    [InlineData("Added")]
    [InlineData("Modified")]
    [InlineData("Moved")]
    public async Task WhenSomethingChangesAfterThePreview_ThenOutdatedAndNothingIsDeleted(string change) {
        // arrange
        var (id, folder) = await AddRecreatableAsync();
        var preview = await PreviewAsync(id);

        if (change == "Added") {
            Write(folder, "novo.txt", "damasco");
        } else if (change == "Modified") {
            File.SetLastWriteTimeUtc(Path.Combine(folder, "um.txt"), new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc));
        } else {
            var other = Directory.CreateDirectory(Path.Combine(_factory.DataDirectory, "folders", "other")).FullName;
            await WaitAsync(_collectionService.UpdateAsync(id, "a", other, Ct));
        }

        var before = Snapshot(_factory.DataDirectory, "folders");

        // act
        var result = await RecreateAsync(id, preview);

        // assert
        Assert.Equal(new RecreationResult(0) { Error = RecreationError.Outdated }, result.Recreation);
        Assert.Equal(before, Snapshot(_factory.DataDirectory, "folders"));
        Assert.Empty(_bin.Deleted);
    }

    [Fact]
    public async Task WhenTheCollectionOrTheFolderCannotBeUsed_ThenTheErrorSaysWhich() {
        // arrange
        var (id, folder) = await AddRecreatableAsync();
        var file = Write(_factory.DataDirectory, "file", "not a folder");
        await _collections.UpdateAsync(new Collections.Collection { Id = id, Name = "a", DirectoryPath = Path.Combine(file, "sub") }, Ct);

        // act
        var unknown = await PreviewAsync(Guid.NewGuid());
        var result = await RecreateAsync(id, await PreviewAsync(id));

        // assert
        Assert.Equal(RecreationError.CollectionNotFound, unknown.Error);
        Assert.Equal(new RecreationResult(0) { Error = RecreationError.FolderUnavailable }, result.Recreation);
        Assert.True(Directory.Exists(folder));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenARunStopsHalfWay_ThenIndexingWaitsUntilTheRecreationEnds(bool afterMoving) {
        // arrange
        var (id, folder) = await AddRecreatableAsync();
        var um = Path.Combine(folder, "um.txt");
        File.Delete(Path.Combine(folder, "tres.txt")); // missing before the run
        var rows = await RowsAsync(id);
        var copies = (await CopiesAsync()).Keys.Order().ToList();
        var entries = DiskEntries();
        _bin.Fail = (call, moved) => call == 2 && moved == afterMoving;

        // act: "dois" is replaced, and "um", the last one, fails
        var stopped = await RecreateAsync(id, await PreviewAsync(id));
        var documents = await _documents.ListAsync(id, Ct);
        var present = documents.Count(row => File.Exists(Path.Combine(folder, row.FileName))
                                             || File.Exists(Path.Combine(folder, TemporaryName(row.Id))));
        var refused = await RunAsync(id);
        _bin.Fail = null;
        var preview = await PreviewAsync(id);
        IndexingResult locked;

        using (new FileStream(Path.Combine(folder, "dois.txt"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
            locked = await RecreateAsync(id, preview);
        }

        var outdated = await RecreateAsync(id, preview with { ToDelete = 9 });
        var stillRefused = await RunAsync(id);
        var completed = await RecreateAsync(id, await PreviewAsync(id));

        // assert
        Assert.Equal(new RecreationResult(0) { Error = RecreationError.Unfinished, FileName = "um.txt" }, stopped.Recreation);
        Assert.Equal(3, present);
        Assert.Equal(new IndexingResult(id) { Error = IndexingError.RecreationUnfinished }, refused);
        Assert.Equal(RecreationError.FileInUse, locked.Recreation!.Error);
        Assert.Equal(RecreationError.Outdated, outdated.Recreation!.Error);
        Assert.Equal(refused, stillRefused);
        Assert.Equal(rows, await RowsAsync(id));
        Assert.Equal(copies, (await CopiesAsync()).Keys.Order());
        Assert.Equal(entries, DiskEntries());
        Assert.Equal(new RecreationResult(3), completed.Recreation);
        Assert.Empty(TemporaryFiles(folder));
        Assert.True(File.Exists(um));
        Assert.Equal(new IndexingResult(id) { Skipped = 3 }, await RunAsync(id));
    }

    [Fact]
    public async Task WhenTheCollectionIsCreatedAgain_ThenTheOldTemporaryFilesDoNotCountAndStay() {
        // arrange
        var (id, folder) = await AddRecreatableAsync();
        _bin.Fail = (call, _) => call == 1;
        await RecreateAsync(id, await PreviewAsync(id));
        _bin.Fail = null;
        var old = TemporaryFiles(folder);
        await WaitAsync(_collectionService.DeleteAsync(id, Ct));
        var created = await AddCollectionForAsync("new", folder);

        // act
        var indexed = await RunAsync(created);
        var recreated = await RecreateAsync(created, await PreviewAsync(created));

        // assert
        Assert.Equal(new IndexingResult(created) { Indexed = 3 }, indexed);
        Assert.Equal(new RecreationResult(3), recreated.Recreation);
        Assert.Equal(3, old.Count);
        Assert.Equal(old, TemporaryFiles(folder));
    }

    [Fact]
    public async Task WhenTheWebStopsDuringARecreation_ThenItEndsAfterTheCurrentDocument() {
        // arrange
        var (id, folder) = await AddRecreatableAsync();
        var (other, _) = await AddCollectionAsync("b");
        var preview = await PreviewAsync(id);
        var stop = Task.CompletedTask;
        _bin.Deleting = _ => {
            _service.Start(other);
            stop = ((IHostedService)_service).StopAsync(CancellationToken.None);
        };

        // act
        var result = await RecreateAsync(id, preview);
        await WaitAsync(stop);

        // assert
        Assert.Equal(new RecreationResult(0) { Error = RecreationError.Unfinished, FileName = "tres.txt" }, result.Recreation);
        Assert.Single(_bin.Deleted);
        Assert.Equal(2, TemporaryFiles(folder).Count);
        Assert.False(_service.Results.ContainsKey(other));
    }

    [Fact]
    public async Task WhenFilesAppearDuringTheRun_ThenTheyAreNeverDeletedOrOverwritten() {
        // arrange
        var (id, folder) = await AddRecreatableAsync();
        var (other, otherFolder) = await AddCollectionAsync("b");
        Write(otherFolder, "um.txt", "abacaxi");
        await RunAsync(other);
        var missing = Path.Combine(folder, "um.txt");
        File.Delete(missing);
        _bin.Deleting = _ => Write(folder, "um.txt", "written by someone else");
        var otherPreview = await PreviewAsync(other);

        // act
        var taken = await RecreateAsync(id, await PreviewAsync(id));
        _bin.Deleting = _ => Write(otherFolder, "novo.txt", "damasco");
        var added = await RecreateAsync(other, otherPreview);

        // assert
        Assert.Equal(new RecreationResult(0) { Error = RecreationError.Unfinished, FileName = "um.txt" }, taken.Recreation);
        Assert.Equal("written by someone else", File.ReadAllText(missing));
        Assert.Single(TemporaryFiles(folder));
        Assert.Equal(new RecreationResult(1), added.Recreation);
        Assert.True(File.Exists(Path.Combine(otherFolder, "novo.txt")));
    }

    [Fact]
    public async Task WhenAFileWithoutACopyCannotBeDeleted_ThenNotDeletedAndIndexingIsAllowed() {
        // arrange
        var (id, folder) = await AddRecreatableAsync();
        Write(folder, "extra.txt", "damasco");
        _bin.Fail = (call, _) => call == 4; // after the three documents

        // act
        var result = await RecreateAsync(id, await PreviewAsync(id));

        // assert
        Assert.Equal(new RecreationResult(3) { Error = RecreationError.NotDeleted, FileName = "extra.txt" }, result.Recreation);
        Assert.Equal(new IndexingResult(id) { Indexed = 1, Skipped = 3 }, await RunAsync(id));
    }

    // Windows can delete for good a file that it said it would keep: RecycleBin.Delete then throws with the file gone.
    [Theory]
    [InlineData(1, 0, RecreationError.Unfinished, "dois.txt")] // the first document
    [InlineData(4, 3, RecreationError.DeletedForGood, "extra.txt")] // the file without a copy
    public async Task WhenAFileIsGoneButDeleteFails_ThenTheRunStopsThere(int call, int recreated, RecreationError error,
                                                                         string fileName) {
        // arrange
        var (id, folder) = await AddRecreatableAsync();
        Write(folder, "extra.txt", "damasco");
        Write(folder, "outro.txt", "embauba");
        _bin.Fail = (number, moved) => number == call && moved;

        // act
        var result = await RecreateAsync(id, await PreviewAsync(id));

        // assert
        Assert.Equal(new RecreationResult(recreated) { Error = error, FileName = fileName }, result.Recreation);
        Assert.Equal(call, _bin.Deleted.Count);
    }

    // Or each run would stop at the next file, and delete again what the one before it wrote.
    [Fact]
    public async Task WhenWindowsDeletesForGoodWhatItWouldRecycle_ThenTheNextDialogSaysSoAndItsRunEnds() {
        // arrange
        var (id, folder) = await AddRecreatableAsync();
        _bin.DeletesForGood = true;
        var stopped = await RecreateAsync(id, await PreviewAsync(id));

        // act
        var preview = await PreviewAsync(id);
        var completed = await RecreateAsync(id, preview);

        // assert
        Assert.Equal(RecreationError.Unfinished, stopped.Recreation!.Error);
        Assert.False(preview.UsesRecycleBin);
        Assert.Equal(new RecreationResult(3), completed.Recreation);
        Assert.Empty(TemporaryFiles(folder));
    }

    [Fact]
    public async Task WhenTheRecreationFailsUnexpectedly_ThenTheResultIsOfARecreation() {
        // arrange
        var (id, _) = await AddRecreatableAsync();
        var preview = await PreviewAsync(id);
        _bin.Deleting = _ => throw new InvalidOperationException("boom");

        // act
        var result = await RecreateAsync(id, preview);

        // assert
        Assert.Equal(new IndexingResult(id) { Recreation = new RecreationResult(0) { Error = RecreationError.Unexpected } }, result);
    }

    [Fact]
    public async Task WhenSomethingRunsOrWaits_ThenNoRecreation_AndDuringOneItsCollectionIsNotIndexed() {
        // arrange
        var (id, _) = await AddRecreatableAsync();
        var (blocked, _) = await AddBlockedCollectionAsync("b");
        var (waiting, _) = await AddCollectionAsync("c");
        var preview = await PreviewAsync(id);
        using var release = new ManualResetEventSlim();
        var deleting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _bin.Deleting = _ => {
            deleting.TrySetResult();
            release.Wait(Limit);
        };

        // act
        await StartBlockedAsync(blocked);
        _service.Start(waiting);
        var whileRunning = _service.Recreate(id, preview);
        _blocking.Release.SetResult();
        await IdleAsync();
        var hadResult = _service.Results.ContainsKey(id);
        var started = _service.Recreate(id, preview);
        await WaitAsync(deleting.Task);
        var progress = _service.Current;
        var again = _service.Recreate(id, preview);
        _service.Start(id, waiting);
        var queued = _service.Waiting;
        var removed = !_service.Results.ContainsKey(id);
        release.Set();
        await IdleAsync();

        // assert
        Assert.False(whileRunning);
        Assert.True(hadResult);
        Assert.True(started);
        Assert.False(again);
        Assert.Equal(new IndexingProgress(id, 0, 3, IsRecreation: true), progress);
        Assert.Equal([waiting], queued);
        Assert.True(removed);
        Assert.Equal(new RecreationResult(3), _service.Results[id].Recreation);
    }

    // Three indexed documents.
    private async Task<(Guid Id, string Folder)> AddRecreatableAsync() {
        var (id, folder) = await AddCollectionAsync("a");
        Write(folder, "um.txt", "abacaxi");
        Write(folder, "dois.txt", "banana");
        Write(folder, "tres.txt", "caqui");
        await RunAsync(id);

        return (id, folder);
    }

    private Task<RecreationPreview> PreviewAsync(Guid id) => _recreation.PreviewAsync(id, Ct);

    private async Task<IndexingResult> RecreateAsync(Guid id, RecreationPreview preview) {
        Assert.True(_service.Recreate(id, preview));
        await IdleAsync();

        return _service.Results[id];
    }

    private static string TemporaryName(Guid documentId) => $"~$InfoPhoenix-{documentId}.tmp";

    private static List<string> TemporaryFiles(string folder) {
        return Directory.GetFiles(folder, "~$InfoPhoenix-*.tmp").Order().ToList();
    }

    // Every entry below the folder, with the bytes and the date of each file.
    private static List<(string Path, string Bytes, DateTime Date)> Snapshot(string root, string folder = "") {
        return Directory.GetFileSystemEntries(Path.Combine(root, folder), "*", SearchOption.AllDirectories)
                        .Order()
                        .Select(path => File.Exists(path)
                            ? (path, Convert.ToBase64String(Read(path)), File.GetLastWriteTimeUtc(path))
                            : (path, "", default))
                        .ToList();

        // Shares the file as the tests that hold one open need it.
        static byte[] Read(string path) {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);

            return bytes.ToArray();
        }
    }

    // Moves the files to a folder instead of the Recycle Bin.
    private sealed class FakeRecycleBin(string folder) : RecycleBin {
        public List<(string Path, bool AllowForGood)> Deleted { get; } = [];

        public Func<string, bool> Accepted { get; set; } = _ => true;

        // Runs before the file of a call is moved.
        public Action<string>? Deleting { get; set; }

        // Whether this call (from 1) fails, asked before and after the file is moved.
        public Func<int, bool, bool>? Fail { get; set; }

        // As a Windows that says it recycles and does not; like RecycleBin, it then stops saying it.
        public bool DeletesForGood { get; set; }

        private bool _deletedForGood;

        public override bool Accepts(string path) => !_deletedForGood && Accepted(path);

        public override void Delete(string path, bool allowForGood) {
            Deleted.Add((path, allowForGood));
            Deleting?.Invoke(path);
            ThrowIfFailing(moved: false);
            File.SetAttributes(path, FileAttributes.Normal); // or the folder of the test cannot be removed
            File.Move(path, System.IO.Path.Combine(folder, $"{Guid.NewGuid():N}-{System.IO.Path.GetFileName(path)}"));
            ThrowIfFailing(moved: true);

            if (DeletesForGood && !allowForGood) {
                _deletedForGood = true;

                throw new IOException("Deleted for good.");
            }
        }

        private void ThrowIfFailing(bool moved) {
            if (Fail?.Invoke(Deleted.Count, moved) == true) {
                throw new IOException("The fake failed.");
            }
        }
    }
}
