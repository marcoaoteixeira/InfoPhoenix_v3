# #63 – Store the document files in the database – plan

Ticket: [#63](https://github.com/marcoaoteixeira/InfoPhoenix/issues/63) (epic #62 "Backup & Restore") · Stack: .NET 11 (`Nameless.InfoPhoenix.Web`) ·
Split: **BACKEND-ONLY** (one .NET developer) · UX spec: not needed (three texts, below) · ADR: none.

"Verified" means tried with a prototype of this plan, in a copy of the solution. The whole Web suite ran on it: only the four tests listed under
"Tests that change" failed, all of them expected.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Copy | `RawDocumentFile`, table `RawDocuments`: document id (key, cascade), modified date of the copy, GZip content. No navigation property on `DocumentFile`, so listing documents cannot load it. | A column in `Documents`. |
| Order of the columns | `Content` is the last property. SQLite walks through the content to reach a column after it: listing 200 dates with 2 MB copies took 430 ms with the content first, under 1 ms with it last (verified). | |
| Date of the copy | Its own, taken from the folder listing, like `DocumentFile.FileModifiedAt`. A file that changes while it is copied has another date in the next run, which copies it again. | Sharing the date of the document: it stays old when the text cannot be read. |
| Text and copy | Decided separately, copy first. A file whose text cannot be read is still stored, and only its text is tried again. | Copy last: a cancel in a slow read loses it. |
| Saving | One copy, one transaction. Only the texts stay in the batch of 50. Memory holds one file. | Copies in the batch: up to 50 files in memory. |
| Counts | Each file once. **Failed**: the text or the copy failed. **Indexed**: its text was read. **Skipped** ("sem alterações"): nothing to do, or only the copy was missing. | Copy only as Indexed: the first run after the update would say that all the files were indexed again. |
| Failure of the file or of the database | The file cannot be read, or is too large: logged, counted, the run goes on. Any other database error (full disk) ends the run as "A indexação falhou", and the previous copy stays (verified). | Counting a full disk as a failure of each file: hides the problem. |
| Full path | `DocumentStore.FindAsync` also returns it, and `IndexedDocument` gets `FilePath`. | Unmapped property on `DocumentFile`: empty when someone forgets to fill it. |
| Change of folder | Stops the run or leaves the queue, and drops the result message, which is about the old folder. Documents, copies and index stay. The next run matches by file name, so a file with the same name and date is only skipped, and keeps its id (verified). | |
| `Collection.LastIndexedAt` | Kept. "Nunca" would be false: the documents were indexed and are still found. | `null`, as today. |

## Migration `StoreDocumentFiles`

The scaffolded code already avoids a table rebuild: two `RenameColumn`, `RenameIndex` (EF Core drops and creates the index), `CreateTable`. Add only this,
between `RenameIndex` and `CreateTable`:

```csharp
// Keeps what comes after the last backslash: rtrim removes from the end every character that is not a backslash.
migrationBuilder.Sql("""
    UPDATE "Documents" SET
        "FileName" = substr("FileName", length(rtrim("FileName", replace("FileName", '\', ''))) + 1),
        "FileNameKey" = substr("FileNameKey", length(rtrim("FileNameKey", replace("FileNameKey", '\', ''))) + 1);
    """);
```

- Verified with `C:\raiz.txt`, `D:\nota.txt\nota.txt`, `C:\a.b\ a.b`, accents, double spaces, emoji and a network path. Ids and dates (to the tick) are kept,
  and each key is still the name in upper case.
- One transaction. The database file and its `-wal` were copied before each of the 13 SQL commands, which is what a kill leaves on disk. The Web started on every copy and
  completed the migration, with all the rows (verified). The recovery of #22 is enough.
- Create it with `dotnet ef migrations add StoreDocumentFiles --project src/Nameless.InfoPhoenix.Web --output-dir Data/Migrations`. **`dotnet ef migrations remove`,
  `migrations list` and `database update` open the database, by default the user's one**: set `InfoPhoenix__DataDirectory` to a temp folder before any `dotnet ef` command.

## API

```csharp
public sealed class DocumentFile {
    public required string FileName { get; set; }        // was FilePath
    public string FileNameKey { get; private set; }      // was FilePathKey; upper case, as today; same unique index
}

public sealed class RawDocumentFile {
    public Guid DocumentId { get; set; }
    public DateTimeOffset FileModifiedAt { get; set; }   // of the file, when it was copied
    public required byte[] Content { get; set; }         // GZip. Last on purpose, say why

    // FileShare.ReadWrite | FileShare.Delete, like the readers; GZipStream over a MemoryStream; date = file.LastWriteTimeUtc
    public static Task<RawDocumentFile> ReadAsync(Guid documentId, FileInfo file, CancellationToken cancellationToken);
}

// InfoPhoenixDbContext: DbSet<RawDocumentFile> RawDocuments; HasKey(DocumentId); HasOne<DocumentFile>().WithOne().HasForeignKey<RawDocumentFile>(DocumentId)

// DocumentStore
Task<(DocumentFile File, string CollectionName, string FilePath)?> FindAsync(Guid id, …);      // Path.Combine(DirectoryPath, FileName)
Task<IReadOnlyDictionary<Guid, DateTimeOffset>> ListCopyDatesAsync(Guid collectionId, …);      // selects only the two columns
Task SaveCopyAsync(RawDocumentFile copy, …);                                                   // adds it, or replaces the one there

public sealed record IndexedDocument(DocumentFile File, string CollectionName, string FilePath, IReadOnlyList<SnippetPart> Text);
public static OriginalFileStatus GetStatus(string path, DateTimeOffset indexedModifiedAt);     // OriginalFile
```

`OpenFileButton` takes `IndexedDocument Document` instead of `File`. `Document.razor` shows and copies `_document.FilePath`; the titles use `File.FileName`.

**`IndexingService.IndexAsync`**

- `filesByName` and `rows` use the file name. The files are read from `file.FullName`.
- `pending` = `NeedsText(row) || NeedsCopy(row)`. `NeedsText` is the condition of today. `NeedsCopy`: no copy, or a copy with another date.
- In the loop, before the `try` of the text: `if (NeedsCopy(row)) { isComplete = await CopyAsync(…); }`. Inside that `try`, the general `catch` would report a
  full disk as an unreadable text (verified).
- `CopyAsync` reads, saves and returns `true`. It returns `false` after a cancel (the check at the start of the `try` then stops the loop), and, with a log, for
  `IOException`, `UnauthorizedAccessException`, `OutOfMemoryException` or `DbUpdateException { InnerException: SqliteException { SqliteErrorCode: 18 } }` (`SQLITE_TOOBIG`).
  Everything else goes up. The token goes to the read, never to the save.
- Evaluate `NeedsText` before the text is saved: the save changes the row. A text that was read is indexed even when the copy failed.
- Order of the writes: rows, then for each file its copy, then the batch (index, dates). A kill at any point leaves a missing copy, an old date or no date, and
  the next run completes each of them.
- Log: "Could not read the text of {FilePath}." and "Could not store a copy of {FilePath}." A locked file logs both, and is counted once.

**`CollectionService.UpdateAsync`**, when the folder changes: `StopAsync(id)`, `Dismiss(id)`, and read `LastIndexedAt` again, because a run that ended while being
stopped has just saved it. `RemoveCollectionAsync` is left for the delete.

## Texts (`Strings.resx`, all changed)

| Key | Text |
|---|---|
| `Collections_Field_PathEditHelp` | Se você trocar a pasta, os documentos atuais continuam na pesquisa até você clicar em "Indexar". Depois disso, ficam só os que estiverem na nova pasta. |
| `Collections_Index_Failed_One` | {0} arquivo não pôde ser lido ou copiado para o banco de dados. (the rest as today) |
| `Collections_Index_Failed_Many` | {0} arquivos não puderam ser lidos ou copiados para o banco de dados. (the rest as today) |

## Developer tasks (three commits, the application works after each)

1. **File name**: `DocumentFile`, `FindAsync`, `IndexedDocument`, `OriginalFile`, the pages, `IndexingService` by name, `RawDocumentFile` and the whole migration,
   with the migration test. One migration only, so the table comes now. (AC: migrated; full path)
2. **Copies**: `ListCopyDatesAsync`, `SaveCopyAsync`, `IndexingService`, log and the two "Failed" texts. (AC: stored, replaced, unreadable, removed, already indexed, too large)
3. **Change of folder**: `CollectionService` and the help text. (AC: documents and copies remain)

## Test strategy

- **Migration** (`InfoPhoenixDbContextTests`, like the test of `InitialCreate`): migrate to `AddDocuments`, insert the paths above with SQL (the entity no longer
  fits), start the Web, and compare ids, dates, names and keys.
- **Copies** (`IndexingServiceTests`): the copy decompresses to the same bytes, also for an empty file; a changed file; a corrupt PDF (stored, `Failed`, and the
  next run leaves its copy alone); a file removed; the collection deleted; copies deleted by the test, then a run (`Skipped`, copies back, the reader not called);
  a file held open like Word does (`FileAccess.ReadWrite, FileShare.Read`).
- **Too large, without a large file**: a `DocumentStore` whose context has a `DbConnectionInterceptor` that calls, when the connection opens,
  `SQLitePCL.raw.sqlite3_limit(connection.Handle, SQLitePCL.raw.SQLITE_LIMIT_LENGTH, 200_000)`. A file of 300,000 random bytes then gets the real error 18, and the
  others are stored (verified). No production code for the test. The real limit is 1,000,000,000 bytes, compressed. Above 2 GB, `MemoryStream` throws `IOException` (verified).
- **Full disk**: the same interceptor with `PRAGMA max_page_count = 1`, and a file that grew: `Unexpected`, the old copy is there, and the next run replaces it (verified).
- **Change of folder**: idle, waiting and running. Rows, copies, entries and date stay, and there is no result. Then a run in the new folder, with one file of the
  same name and date, and one missing: `Skipped` 1, `Removed` 1, same id.

**Tests that change**: `WhenFilesCannotBeRead…` (two logs for each file) and the "Moving" half of `WhenDeletingOrMovingTheCollectionBeingIndexed…`,
`WhenDeletingOrMovingAWaitingCollection…` (the documents stay). `WhenThePathChangesOnlyInCase…` only if `RowsAsync` builds the full path. `IndexingMessageTests` has the old "Failed" texts. The others need just the new names.

**By hand**, with a temp data directory: index `resources/sample_docs`; open one `.docx` in Word, change the date of the file and index again; open the page of a document, copy the path,
open the file; change the folder, search, open a document (says that the file is missing), index.

## Security

- No new entry point. The database now holds the content of the documents, with the same protection as the files: the folder of the user. Never log content.
- For #65 and #66: `FileName` read from a `.bkp` is not trusted. Refuse one that is not `Path.GetFileName(FileName)`, or it could write outside the folder.

## Risks

- **Time**: a copy costs about 18 ms (probably because each save closes the database). The test with 1,000 small files took 24 s instead of 6 s (measured). It happens once for each new or changed
  file. That test has a limit of 60 s for each run: watch it in the CI.
- **Size**: SQLite reuses the space of a removed copy but does not give it back, so the database and its backups do not get smaller.
- **Older Web**: it cannot open a migrated database. Matters for the rollback of an update, when that exists.
- `Down` of the migration does not bring the folder back. Nothing runs it.

No ADR: the project records its decisions in the plans, as it did for the tables of #6 and #26.
