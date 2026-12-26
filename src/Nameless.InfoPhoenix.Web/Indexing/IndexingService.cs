using System.Collections.Immutable;
using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Nameless.InfoPhoenix.Web.Collections;
using Nameless.InfoPhoenix.Web.Documents;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     Indexes one collection at a time in the background, in the order of a queue. No page or request owns a run.
/// </summary>
public sealed class IndexingService(
    CollectionStore collections, DocumentStore documents, DocumentIndex index, DocumentReaders readers,
    DocumentRecreation recreation, ILogger<IndexingService> logger) : IHostedService {
    private const int BatchSize = 50;
    private static readonly TimeSpan ReportInterval = TimeSpan.FromMilliseconds(250);

    private readonly Lock _lock = new();
    private CancellationTokenSource _cancellation = new();

    /// <summary>
    ///     The run in progress; <see langword="null" /> when nothing is running.
    /// </summary>
    public IndexingProgress? Current { get; private set; }

    /// <summary>
    ///     Whether the run in progress was told to stop.
    /// </summary>
    public bool IsStopping => _cancellation.IsCancellationRequested;

    /// <summary>
    ///     The collections that wait for their run, in order.
    /// </summary>
    public ImmutableList<Guid> Waiting { get; private set; } = [];

    /// <summary>
    ///     The last run of each collection since the Web started.
    /// </summary>
    public ImmutableDictionary<Guid, IndexingResult> Results { get; private set; } = ImmutableDictionary<Guid, IndexingResult>.Empty;

    /// <summary>
    ///     Raised on a background thread when the progress changed (<see langword="null" />) or a run ended (its result).
    ///     A handler must not throw.
    /// </summary>
    public event Action<IndexingResult?>? Changed;

    /// <summary>
    ///     The last run started; it never fails. For tests.
    /// </summary>
    internal Task Running { get; private set; } = Task.CompletedTask;

    /// <summary>
    ///     Puts collections in the queue and returns at once. One that waits or runs is ignored. Errors come in
    ///     <see cref="Results" />.
    /// </summary>
    public void Start(params IEnumerable<Guid> collectionIds) {
        lock (_lock) {
            foreach (var id in collectionIds) {
                if (Current?.CollectionId != id && !Waiting.Contains(id)) {
                    Waiting = Waiting.Add(id);
                    Results = Results.Remove(id);
                }
            }

            if (Current is null) {
                StartNext();
            }
        }
    }

    /// <summary>
    ///     Starts "Recriar documentos" for a collection and returns at once. <see langword="false" />, and nothing
    ///     happens, when a run is in progress: what the user confirmed could change while it waits.
    /// </summary>
    public bool Recreate(Guid collectionId, RecreationPreview confirmed) {
        ArgumentNullException.ThrowIfNull(confirmed);

        lock (_lock) {
            if (Current is not null) {
                return false;
            }

            Results = Results.Remove(collectionId);
            Begin(new IndexingProgress(collectionId, Done: 0, Total: 0, IsRecreation: true), confirmed);

            return true;
        }
    }

    /// <summary>
    ///     Takes a collection out of the queue, or stops its run and waits for the end. The files already read are saved.
    /// </summary>
    public async Task StopAsync(Guid collectionId) {
        CancellationTokenSource cancellation;
        Task running;

        lock (_lock) {
            Waiting = Waiting.Remove(collectionId);

            if (Current?.CollectionId != collectionId) {
                return;
            }

            (cancellation, running) = (_cancellation, Running);
        }

        await cancellation.CancelAsync();
        await running;
    }

    /// <summary>
    ///     Forgets the result of a collection.
    /// </summary>
    public void Dismiss(Guid collectionId) {
        lock (_lock) {
            Results = Results.Remove(collectionId);
        }
    }

    /// <summary>
    ///     Removes the documents of a collection from the index and the table, stopping its run first. An index that
    ///     cannot be opened is logged and does not stop the removal of the rows.
    /// </summary>
    public async Task RemoveCollectionAsync(Guid collectionId) {
        await StopAsync(collectionId);

        // Its message would describe documents that are gone.
        Dismiss(collectionId);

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
    // Nothing else starts: the queue does not survive the Web.
    async Task IHostedService.StopAsync(CancellationToken cancellationToken) {
        CancellationTokenSource cancellation;
        Task running;

        lock (_lock) {
            Waiting = [];
            (cancellation, running) = (_cancellation, Running);
        }

        await cancellation.CancelAsync();
        await running.WaitAsync(cancellationToken);
    }

    // Only inside the lock.
    private void StartNext() {
        if (Waiting.IsEmpty) {
            Current = null;

            return;
        }

        var collectionId = Waiting[0];
        Waiting = Waiting.RemoveAt(0);
        Begin(new IndexingProgress(collectionId, Done: 0, Total: 0), confirmed: null);
    }

    // Only inside the lock. With "confirmed" the run is a recreation.
    private void Begin(IndexingProgress progress, RecreationPreview? confirmed) {
        Current = progress;
        _cancellation = new CancellationTokenSource();

        var token = _cancellation.Token;
        Running = Task.Run(() => RunAsync(progress.CollectionId, confirmed, token), CancellationToken.None);
    }

    private async Task RunAsync(Guid collectionId, RecreationPreview? confirmed, CancellationToken cancellationToken) {
        IndexingResult result;

        try {
            Changed?.Invoke(null);
            result = confirmed is null
                ? await IndexAsync(collectionId, cancellationToken)
                : await RecreateAsync(collectionId, confirmed, cancellationToken);
            logger.LogRunEnded(result);
        }
        catch (Exception ex) {
            logger.LogRunFailed(ex, collectionId);
            result = confirmed is null
                ? new IndexingResult(collectionId) { Error = IndexingError.Unexpected }
                : new IndexingResult(collectionId) { Recreation = new RecreationResult(0) { Error = RecreationError.Unexpected } };
        }

        readers.Close();

        // The next run starts here, after the readers are closed: they must not close under it.
        lock (_lock) {
            Results = Results.SetItem(collectionId, result);
            StartNext();
        }

        Changed?.Invoke(result);
    }

    private async Task<IndexingResult> RecreateAsync(Guid collectionId, RecreationPreview confirmed,
                                                     CancellationToken cancellationToken) {
        var sinceReport = Stopwatch.StartNew();

        var outcome = await recreation.RunAsync(collectionId, confirmed, (done, total) => {
            Current = new IndexingProgress(collectionId, done, total, IsRecreation: true);

            // The first one too: it ends the "preparing".
            if (done == 0 || sinceReport.Elapsed >= ReportInterval) {
                Changed?.Invoke(null);
                sinceReport.Restart();
            }
        }, cancellationToken);

        return new IndexingResult(collectionId) { Recreation = outcome };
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
        var filesByName = files.ToDictionary(file => file.Name, StringComparer.OrdinalIgnoreCase);
        var rows = (await documents.ListAsync(collectionId, CancellationToken.None))
           .ToDictionary(row => row.FileName, StringComparer.OrdinalIgnoreCase);

        // Before anything is removed: the copies of the files that are missing must stay.
        if (DocumentRecreation.IsUnfinished(collection.DirectoryPath, rows.Values.Select(row => row.Id))) {
            return new IndexingResult(collectionId) { Error = IndexingError.RecreationUnfinished };
        }

        var entries = index.ListDocumentIds(collectionId);

        var missing = rows.Values.Where(row => !filesByName.ContainsKey(row.FileName)).Select(row => row.Id).ToList();
        var orphans = entries.Except(rows.Values.Select(row => row.Id));

        foreach (var id in missing.Concat(orphans)) {
            index.Remove(id);
        }

        index.Commit();
        await documents.RemoveAsync(missing, CancellationToken.None);

        var added = files.Where(file => !rows.ContainsKey(file.Name))
                         .Select(file => new DocumentFile {
                             Id = Guid.NewGuid(),
                             CollectionId = collectionId,
                             FileName = file.Name,
                             FileModifiedAt = file.LastWriteTimeUtc
                         })
                         .ToList();
        await documents.AddAsync(added, CancellationToken.None);

        foreach (var row in added) {
            rows.Add(row.FileName, row);
        }

        var copyDates = await documents.ListCopyDatesAsync(collectionId, CancellationToken.None);

        bool NeedsText(DocumentFile row) => row.LastIndexedAt is null
                                            || row.FileModifiedAt != filesByName[row.FileName].LastWriteTimeUtc
                                            || !entries.Contains(row.Id);

        bool NeedsCopy(DocumentFile row) => !copyDates.TryGetValue(row.Id, out var date)
                                            || date != filesByName[row.FileName].LastWriteTimeUtc;

        // In the order of the folder listing.
        var pending = files.Select(file => rows[file.Name]).Where(row => NeedsText(row) || NeedsCopy(row)).ToList();

        Current = new IndexingProgress(collectionId, Done: 0, pending.Count);
        Changed?.Invoke(null);

        var batch = new List<DocumentFile>();
        var sinceReport = Stopwatch.StartNew();
        var (done, indexed, skipped, failed, cancelled) = (0, 0, files.Count - pending.Count, 0, false);

        foreach (var row in pending) {
            var file = filesByName[row.FileName];
            var needsText = NeedsText(row);
            // The copy first: a file whose text cannot be read is stored too.
            var isFailed = NeedsCopy(row) && !await CopyAsync(row.Id, file, cancellationToken);
            string? text = null;

            try {
                cancellationToken.ThrowIfCancellationRequested(); // some readers cannot be cancelled

                if (needsText) {
                    text = await readers.Find(file.FullName)!.ReadAsync(file.FullName, cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
                cancelled = true;

                break;
            }
            catch (Exception ex) {
                logger.LogUnreadableFile(ex, file.FullName);
                isFailed = true;
            }

            // Outside the try: a failure of the index ends the run, it is not the file's fault.
            if (text is not null) {
                index.Save(row.Id, collectionId, row.FileName, text);
                // Set in memory only; the row is saved after the commit.
                row.FileModifiedAt = file.LastWriteTimeUtc;
                row.LastIndexedAt = DateTimeOffset.UtcNow;
                batch.Add(row);
            }

            // Each file is counted once.
            if (isFailed) {
                failed++;
            } else if (needsText) {
                indexed++;
            } else {
                skipped++;
            }

            if (batch.Count == BatchSize) {
                await SaveAsync(batch);
            }

            Current = new IndexingProgress(collectionId, ++done, pending.Count);

            if (sinceReport.Elapsed >= ReportInterval) {
                Changed?.Invoke(null);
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
            Skipped = skipped,
            Failed = failed,
            Unsupported = allFiles.Length - files.Count
        };
    }

    // False when the file could not be copied, or the run was cancelled. A database that cannot save ends the run.
    // The token goes to the read, never to the save.
    private async Task<bool> CopyAsync(Guid documentId, FileInfo file, CancellationToken cancellationToken) {
        try {
            var copy = await RawDocumentFile.ReadAsync(documentId, file, cancellationToken);
            await documents.SaveCopyAsync(copy, CancellationToken.None);

            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
            return false;
        }
        // Only what is the fault of the file, also when it is too large for the database.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OutOfMemoryException
                                       or DbUpdateException { InnerException: SqliteException { SqliteErrorCode: SQLitePCL.raw.SQLITE_TOOBIG } }) {
            logger.LogUncopiedFile(ex, file.FullName);

            return false;
        }
    }

    // The index first: a row is dated only when its text is on disk.
    private async Task SaveAsync(List<DocumentFile> batch) {
        index.Commit();
        await documents.UpdateAsync(batch, CancellationToken.None);
        batch.Clear();
    }
}
