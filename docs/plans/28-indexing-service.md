# #28 – Incremental indexing service – plan

Ticket: [#28](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/28) (epic #24 "Document indexing with Lucene") ·
Stack: .NET 11 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer) · UX spec: not needed (no UI) · ADR: none.

## Goal

One class that indexes a collection in the background, reports progress and can be cancelled. Deleting a collection, or changing its
folder, also removes its documents from the index and the table.
Out of scope: button, messages and pt-BR texts (#29), search (#30), other file types (#31 to #35).

## Public API

In the existing `Indexing/` folder:

```csharp
// Indexing/IndexingService.cs – singleton, also registered as a hosted service
public sealed class IndexingService(CollectionStore collections, DocumentStore documents, DocumentIndex index,
                                    DocumentReaders readers, ILogger<IndexingService> logger) : IHostedService {
    IndexingProgress? Current { get; }              // null when nothing is running
    IndexingResult? LastResult { get; }             // last run since the Web started; null before the first
    event Action? Changed;                          // raised on a background thread

    IndexingError? Start(Guid collectionId);        // returns at once: null = started, or AlreadyRunning
    void Cancel();                                  // no effect when nothing is running
    Task RemoveCollectionAsync(Guid collectionId);  // for CollectionService: stops its run, then removes its documents

    internal Task Running { get; }                  // ends with the run and never fails; for tests
}

public enum IndexingError { AlreadyRunning, CollectionNotFound, FolderUnavailable, Unexpected }

// Total is 0 while the folder is being compared; after that, the number of files to index.
public sealed record IndexingProgress(Guid CollectionId, int Done, int Total);

// The counts are zero when there is an Error.
public sealed record IndexingResult(Guid CollectionId) {
    // init properties: IndexingError? Error, bool Cancelled, int Indexed, Removed, Skipped, Failed, Unsupported
}

// Collections/CollectionStore.cs – changes only this column
Task SetLastIndexedAtAsync(Guid id, DateTimeOffset value, CancellationToken cancellationToken = default);
```

`Start` returns only `AlreadyRunning`. The other errors come in `LastResult`, because the collection and the folder are read in the
background: a network folder that is offline can take a while to answer.

## Decisions

"Verified" means tried in a prototype in a copy of this solution.

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Where the run lives | `Task.Run` inside the **singleton**. No page or request owns it, so leaving the page does not affect it. | `BackgroundService` with a queue: there is one run at a time and nothing to queue. |
| Shutdown | The singleton is a **hosted service**. Its `StopAsync` cancels the run and waits for it, while the index is still open. With a run in progress, the real Web exited 0.5 s after the shutdown call, and the next run did only the remaining files (verified). A file that takes longer than the App's 5 s ends in a kill, which is safe. | Only `ApplicationStopping`: the index could close while the run is still writing. |
| Cancel | Stops the current read, or waits for the current file if its reader cannot stop. **The files already done in the batch are saved**, so the work is kept and the counts are right. | Discard the batch: the same files are read again. |
| Batch | 50 files, as in #25. 200 is only 2 s faster for 1000 files (verified), and a kill loses more work. | – |
| Failed file | Counted and logged with its path. **Its row does not change**, so the next run tries it again. A new file keeps an empty indexed date; a changed file keeps its old date. | An "error" column: nothing needs it. |
| Old text of a changed file that cannot be read | **Kept in the index.** The file is usually just open in another program, and would otherwise disappear from the search. | Remove it. |
| Unsupported files | Ignored, with no row. Counted in `Unsupported`, never in `Skipped`. While only `.txt` is supported, a folder of PDFs would otherwise report only zeros. #29 decides whether to show it. | Not counted. |
| Missing or unreadable folder | `GetFiles()` throws `IOException` (missing folder, unplugged drive, offline network folder) or `UnauthorizedAccessException` (access denied) (verified). This is the **first step, before anything is removed**. | `Directory.Exists` first: the folder can still disappear right after it. |
| Rename during a run | The run writes the date with `ExecuteUpdateAsync` on one column, so a rename is kept (verified). | `UpdateAsync`: would restore the old name. |
| Changed event | At the start, when the comparison ends, at most every 250 ms while indexing, and at the end. 1000 files gave 22 events (verified). | Once per file: hundreds of page updates per second. |
| Entries in the index without a row | Not expected from this code, but possible after a removal that failed or a restored database backup. Each run removes the ones of its collection, with one `Except`. | – |

### Delete and change of folder

`CollectionService` receives `IndexingService`, which uses only the stores, so there is no cycle.

- `RemoveCollectionAsync`: if this collection is being indexed, cancel and wait. Then remove it from the index, commit, and remove its rows.
- `DeleteAsync`: calls it, then deletes the collection as today.
- `UpdateAsync`: when the path really changed (`OrdinalIgnoreCase`), calls it and sets `LastIndexedAt` to null before saving.
  A rename, or a change only in upper and lower case, removes nothing.
- **Index that cannot be opened:** logged, and the operation continues. A damaged index must not stop the user from deleting a
  collection. What stays in the index has no row, so #30 skips it.
- **Kill in between:** the collection still exists without index entries, and its next run indexes everything again.

## The run

| Step | What | If the Web is killed after it, the next run |
|---|---|---|
| 1 | Read the collection, then list the folder. An error ends the run here. | Starts again. |
| 2 | Compare files, rows (`ListAsync`) and index (`ListDocumentIds`). | Starts again. |
| 3 | Index: remove the missing files and the entries without a row. **Commit.** | Still finds the rows, and removes them. |
| 4 | Rows: remove the missing files. | Continues. |
| 5 | Rows: add all new files, with `LastIndexedAt` null. | Indexes them, with the same ids. |
| 6 | For each file to index, read its text and save it in the index (not committed). | Indexes them again: the rows have not changed. |
| 7 | Every 50 files, and at the end or on cancel: index **commit**. | Indexes them again. The same id replaces the entry, so nothing is duplicated. |
| 8 | After each commit: one `UpdateAsync` with both dates of these files. | Skips them. |
| 9 | If not cancelled, set the collection's `LastIndexedAt`. Failed files do not prevent it. | Finds nothing to do and sets the date. |

A file is **skipped** only when its row has a `LastIndexedAt`, `FileModifiedAt` is equal to the file's date, and its id is in the index.
Any different date counts as a change, also an older one. The file date comes from the listing, so it is always older than the read.

**Verified with real kills**, with 100 changed, 10 removed and 60 new files: one at each of 8 points (after steps 3, 5, in 6, twice in 7
and 8, before 9) and 16 at different times. After each one, no changed file was marked as up to date. The next run left 170 files,
170 rows and 170 entries with the current text, and a further run indexed nothing.

### Time and memory (verified, debug build)

| Files | First run | Second run | Memory (starts at about 80 MB) |
|---|---|---|---|
| 1000 of 500 words | 6.3 s | 0.3 s | 121 MB |
| 1000 of 5000 words | 12.8 s | 0.5 s | 139 MB |

Removing 1000 documents took about 0.1 s.

## Developer tasks (build order)

1. **`CollectionStore.SetLastIndexedAtAsync`**, with its test. (AC6)
2. **`IndexingError`, `IndexingProgress` and `IndexingResult`**, one file each.
3. **`IndexingService`** (AC1 to AC8):
   - `Start` checks and sets `Current` inside a `Lock`, creates a new `CancellationTokenSource`, and sets `Running`.
   - `RunAsync` catches everything else as `Unexpected` and logs it. It sets `LastResult`, then `Current = null`, then raises `Changed`.
   - Only the run's reads receive its token. Database calls inside the run do not, so a cancel never leaves a batch half saved.
   - The loop, with only the read inside the `try`:

   ```csharp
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

       if (text is not null) {
           index.Save(row.Id, collectionId, Path.GetFileName(row.FilePath), text);
           // Set in memory only; the row is saved after the commit.
           row.FileModifiedAt = files[row.FilePath].LastWriteTimeUtc;
           row.LastIndexedAt = DateTimeOffset.UtcNow;
           batch.Add(row);
           indexed++;
       }

       // Save the batch when it has 50 files; then update Current and raise Changed if 250 ms have passed.
   }
   ```

   - Log messages with `[LoggerMessage]`, as in `CollectionsLog`: unreadable file, folder unavailable, run failed, removal failed, run ended.
4. **`Program.cs`**, after `DocumentStore`:

   ```csharp
   builder.Services.AddSingleton<IndexingService>();
   builder.Services.AddHostedService(sp => sp.GetRequiredService<IndexingService>()); // stops a run before the index closes
   ```

5. **`CollectionService`**: `DeleteAsync` and `UpdateAsync` as above. Its comments change with it. (scope 4)
6. **Existing tests**:
   - `CollectionServiceTests.WhenUpdating_ThenPositionAndLastIndexedAtPreserved` also changes the path, so it fails now. Make it a
     rename only; the new path case is in the list below.
   - `InfoPhoenixWebFactory`: see "Test setup".
7. **New tests**, below, written along with each step.

With the prototype, the Web project builds without warnings and the test in task 6 is the only existing one that fails.

## Test strategy

### Test setup

`Indexing/IndexingServiceTests.cs` uses the database of an `InfoPhoenixWebFactory`, but **creates the other objects itself**:

- `CollectionStore`, `DocumentStore` and `AppPaths` come from the factory.
- The test creates `DocumentIndex`, `DocumentReaders([new TxtDocumentReader(), blockingReader])`, `IndexingService` and
  `CollectionService`. Do not use the factory's own `CollectionService` here: it would open the same index a second time, and fail.
- The test class is `IDisposable`: it disposes **the index first, then the factory**.

Other tests delete collections through the factory, which now opens the host's index. Close it before the folder is deleted
(see the #25 plan):

```csharp
public override async ValueTask DisposeAsync() {
    // The host may still be closing the index after this returns, and its folder is about to be deleted.
    Services.GetRequiredService<DocumentIndex>().Dispose();

    await base.DisposeAsync();
}
```

Put it in `DisposeAsync`, not in `Dispose(bool)`: the base class calls `Dispose(bool)` a second time after the host is gone, and 65
tests failed that way (verified).

**No sleeps:** a `BlockingReader` for the extension `.block` completes a `Started` task when called, then waits for a `Release` task or the
cancellation (`Release.Task.WaitAsync(ct)`). Create both with `RunContinuationsAsynchronously`. Tests wait for `Started`, act, and
then await `service.Running`, with `WaitAsync` and a time limit so that a failure does not hang.

### Tests

| AC | Test |
|---|---|
| AC1 | Run twice: the second has only `Skipped`. |
| AC2 | Add one, change one, remove one: only these are counted, and the index has the new text. Include a change to an **older** date. A subfolder and a `.zip` are not indexed; the `.zip` counts as `Unsupported`. |
| AC3 | Changed file locked with `FileShare.None`: `Failed = 1`, the others are indexed, and its old text is still found. Unlocked: the next run indexes it. Same for a new file. |
| AC4 | Folder moved away: `FolderUnavailable`, with rows and entries unchanged. Unknown collection: `CollectionNotFound`. |
| AC5 | Files `1.txt`, `2.block`, `3.block`: cancel while blocked. `Cancelled`, `Indexed = 1`, `LastIndexedAt` null. The next run indexes the other two, with 3 entries in the index. |
| AC5 | A kill between steps 7 and 8, simulated: save new text in the index for a changed file, commit, and leave its row. The next run indexes it, with one entry. |
| AC6 | Rename while blocked, then release: the new name and the date are both saved. |
| AC7 | Two collections. Dispose the index, delete its folder, create the objects again: each run indexes all its files. |
| AC8 | 1000 small generated files: 1000 rows and entries. Then one run per folder of `resources/sample_docs`, found as in `StringsTests`: `Indexed` is its number of `.txt` files. |
| Scope 1 | While blocked: `Start` returns `AlreadyRunning`, and `Current` has the collection and the numbers. |
| Scope 4 | Delete while blocked, and change the path while blocked: nothing is running, no entries and no rows. With the new path, `LastIndexedAt` is null. Another collection keeps its documents. |
| Scope 4 | Path changed only in case: nothing is removed. |
| Scope 4 | A second `DocumentIndex` holds the lock: the run ends with `Unexpected`, and the collection can still be deleted. |
| – | An entry without a row is removed by the next run. |
| – | `IHostedService.StopAsync` while blocked ends the run as cancelled. The factory's `IHostedService` list contains the `IndexingService`. |

Not automated: real kills, checked above; and a folder without permission, because a test run as administrator can still read it.

## Rules for the next tickets

- **#29**: handle `Changed` with `InvokeAsync(StateHasChanged)` and unsubscribe when the page is disposed. A handler must not throw.
- **#29**: a run ended when `Current` is null; then show `LastResult` and reload the collections. Read `Current` when the page opens.
- **#29**: add one text per `IndexingError` and a test like the one for `CollectionError`.
- **#30**: skip results that have no row in SQLite, as already planned.
- **#31 to #35**: cancelling, closing and deleting wait for the current file, so a slow reader should honour its token where it can.

## Security

No new entry point: only the UI calls the service. Files are opened only for reading, through the readers. File paths are logged, document
text never. A folder that cannot be listed never removes anything.

## Accepted behaviour

- **Folder that exists but is empty**: its documents are removed from the index. The files are what the user sees in the folder.
- **Drive removed during a run**: the remaining files count as failed, nothing is removed, and the next run tries them again.
- **Same date, different content**: not noticed. This includes a kill between steps 7 and 8 followed by restoring the old file
  with its old date.
- **Rename saved at the instant a run ends**: the card may show the previous indexing date until the next run. Only the display is affected.
- **Case-sensitive folder** with two names that differ only in case (see #26): the run ends as `Unexpected`.
- **Index that failed to open** (locked or damaged): every run keeps ending as `Unexpected` until the Web restarts.
- **Very large file**: read whole into memory. One of 180 MB took 19 s. Cancel waits for it, and closing the App kills the Web, safely.
- **Run started at the same moment as a path change or delete of its collection**: it can index the old folder. After a path change, the next run
  repairs it. After a delete, entries of no collection may stay in the index, and #30 skips results without a row. #29 disables the index
  button while a save or delete is in progress.

No ADR needed: no new package, schema change or external API. The rules come from the epic and the plans of #25 to #27.
