using System.Diagnostics;
using Nameless.InfoPhoenix.Web.Collections;
using Nameless.InfoPhoenix.Web.Documents;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     Indexes one collection at a time in the background. No page or request owns a run.
/// </summary>
public sealed class IndexingService(
    CollectionStore collections, DocumentStore documents, DocumentIndex index, DocumentReaders readers,
    ILogger<IndexingService> logger) : IHostedService {
    private const int BatchSize = 50;
    private static readonly TimeSpan ReportInterval = TimeSpan.FromMilliseconds(250);

    private readonly Lock _lock = new();
    private CancellationTokenSource _cancellation = new();

    /// <summary>
    ///     The run in progress; <see langword="null" /> when nothing is running.
    /// </summary>
    public IndexingProgress? Current { get; private set; }

    /// <summary>
    ///     The last run since the Web started; <see langword="null" /> before the first one ends.
    /// </summary>
    public IndexingResult? LastResult { get; private set; }

    /// <summary>
    ///     Raised on a background thread when <see cref="Current" /> or <see cref="LastResult" /> changed. A handler must
    ///     not throw.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    ///     Ends with the run and never fails; for tests.
    /// </summary>
    internal Task Running { get; private set; } = Task.CompletedTask;

    /// <summary>
    ///     Starts indexing a collection and returns at once: <see langword="null" />, or
    ///     <see cref="IndexingError.AlreadyRunning" />. Other errors come in <see cref="LastResult" />.
    /// </summary>
    public IndexingError? Start(Guid collectionId) {
        lock (_lock) {
            if (Current is not null) {
                return IndexingError.AlreadyRunning;
            }

            Current = new IndexingProgress(collectionId, Done: 0, Total: 0);
            _cancellation = new CancellationTokenSource();

            var token = _cancellation.Token;
            Running = Task.Run(() => RunAsync(collectionId, token), CancellationToken.None);
        }

        return null;
    }

    /// <summary>
    ///     Cancels the run in progress, if any. The files already read are saved.
    /// </summary>
    public void Cancel() {
        _cancellation.Cancel();
    }

    /// <summary>
    ///     Forgets <see cref="LastResult" />.
    /// </summary>
    public void DismissLastResult() {
        LastResult = null;
    }

    /// <summary>
    ///     Removes the documents of a collection from the index and the table, stopping its run first. An index that
    ///     cannot be opened is logged and does not stop the removal of the rows.
    /// </summary>
    public async Task RemoveCollectionAsync(Guid collectionId) {
        if (Current?.CollectionId == collectionId) {
            Cancel();
            await Running;
        }

        // Its message would describe documents that are gone.
        if (LastResult?.CollectionId == collectionId) {
            LastResult = null;
        }

        try {
            index.RemoveCollection(collectionId);
            index.Commit();
        }
        catch (Exception ex) {
            logger.LogRemovalFailed(ex, collectionId);
        }

        var rows = await documents.ListAsync(collectionId);
        await documents.RemoveAsync(rows.Select(row => row.Id));
    }

    Task IHostedService.StartAsync(CancellationToken cancellationToken) {
        return Task.CompletedTask;
    }

    // The host stops this before it disposes the index, so the run must end first.
    Task IHostedService.StopAsync(CancellationToken cancellationToken) {
        Cancel();

        return Running.WaitAsync(cancellationToken);
    }

    private async Task RunAsync(Guid collectionId, CancellationToken cancellationToken) {
        IndexingResult result;

        try {
            Changed?.Invoke();
            result = await IndexAsync(collectionId, cancellationToken);
            logger.LogRunEnded(result);
        }
        catch (Exception ex) {
            logger.LogRunFailed(ex, collectionId);
            result = new IndexingResult(collectionId) { Error = IndexingError.Unexpected };
        }

        readers.Close();

        LastResult = result;
        Current = null;
        Changed?.Invoke();
    }

    // Only the reads receive the token: a cancel must never leave a batch half saved.
    // The order of the writes matters: whenever the Web is killed, the next run completes the work.
    private async Task<IndexingResult> IndexAsync(Guid collectionId, CancellationToken cancellationToken) {
        var collection = await collections.GetAsync(collectionId, CancellationToken.None);

        if (collection is null) {
            return new IndexingResult(collectionId) { Error = IndexingError.CollectionNotFound };
        }

        FileInfo[] allFiles;

        try {
            // Must throw when access is denied: an empty list would remove every document.
            allFiles = new DirectoryInfo(collection.DirectoryPath).GetFiles()
               .Where(file => !file.Name.StartsWith("~$", StringComparison.Ordinal)) // Office's marks of open documents
               .ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            logger.LogFolderUnavailable(ex, collection.DirectoryPath);

            return new IndexingResult(collectionId) { Error = IndexingError.FolderUnavailable };
        }

        var files = allFiles.Where(file => readers.Find(file.FullName) is not null).ToList();
        var filesByPath = files.ToDictionary(file => file.FullName, StringComparer.OrdinalIgnoreCase);
        var rows = (await documents.ListAsync(collectionId, CancellationToken.None))
           .ToDictionary(row => row.FilePath, StringComparer.OrdinalIgnoreCase);
        var entries = index.ListDocumentIds(collectionId);

        var missing = rows.Values.Where(row => !filesByPath.ContainsKey(row.FilePath)).Select(row => row.Id).ToList();
        var orphans = entries.Except(rows.Values.Select(row => row.Id));

        foreach (var id in missing.Concat(orphans)) {
            index.Remove(id);
        }

        index.Commit();
        await documents.RemoveAsync(missing, CancellationToken.None);

        var added = files.Where(file => !rows.ContainsKey(file.FullName))
                         .Select(file => new DocumentFile {
                             Id = Guid.NewGuid(),
                             CollectionId = collectionId,
                             FilePath = file.FullName,
                             FileModifiedAt = file.LastWriteTimeUtc
                         })
                         .ToList();
        await documents.AddAsync(added, CancellationToken.None);

        foreach (var row in added) {
            rows.Add(row.FilePath, row);
        }

        // In the order of the folder listing.
        var pending = files.Select(file => rows[file.FullName])
                           .Where(row => row.LastIndexedAt is null
                                         || row.FileModifiedAt != filesByPath[row.FilePath].LastWriteTimeUtc
                                         || !entries.Contains(row.Id))
                           .ToList();

        Current = new IndexingProgress(collectionId, Done: 0, pending.Count);
        Changed?.Invoke();

        var batch = new List<DocumentFile>();
        var sinceReport = Stopwatch.StartNew();
        var (done, indexed, failed, cancelled) = (0, 0, 0, false);

        foreach (var row in pending) {
            string? text = null;

            try {
                cancellationToken.ThrowIfCancellationRequested(); // some readers cannot be cancelled
                text = await readers.Find(row.FilePath)!.ReadAsync(row.FilePath, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
                cancelled = true;

                break;
            }
            catch (Exception ex) {
                logger.LogUnreadableFile(ex, row.FilePath);
                failed++;
            }

            // Outside the try: a failure of the index ends the run, it is not the file's fault.
            if (text is not null) {
                index.Save(row.Id, collectionId, Path.GetFileName(row.FilePath), text);
                // Set in memory only; the row is saved after the commit.
                row.FileModifiedAt = filesByPath[row.FilePath].LastWriteTimeUtc;
                row.LastIndexedAt = DateTimeOffset.UtcNow;
                batch.Add(row);
                indexed++;
            }

            if (batch.Count == BatchSize) {
                await SaveAsync(batch);
            }

            Current = new IndexingProgress(collectionId, ++done, pending.Count);

            if (sinceReport.Elapsed >= ReportInterval) {
                Changed?.Invoke();
                sinceReport.Restart();
            }
        }

        await SaveAsync(batch);

        if (!cancelled) {
            await collections.SetLastIndexedAtAsync(collectionId, DateTimeOffset.UtcNow, CancellationToken.None);
        }

        return new IndexingResult(collectionId) {
            Cancelled = cancelled,
            Indexed = indexed,
            Removed = missing.Count,
            Skipped = files.Count - pending.Count,
            Failed = failed,
            Unsupported = allFiles.Length - files.Count
        };
    }

    // The index first: a row is dated only when its text is on disk.
    private async Task SaveAsync(List<DocumentFile> batch) {
        index.Commit();
        await documents.UpdateAsync(batch, CancellationToken.None);
        batch.Clear();
    }
}
