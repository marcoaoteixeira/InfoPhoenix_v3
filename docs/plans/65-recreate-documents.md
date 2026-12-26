# #65 – Recreate the documents of a collection – plan

Ticket: [#65](https://github.com/marcoaoteixeira/InfoPhoenix/issues/65) (epic #62 "Backup & Restore") · Stack: .NET 11, Blazor Server + MudBlazor
(`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer) · UX spec: not needed (same row, dialog and alert as #102; texts below) · ADR: none.

"Verified" means tried on Windows 11 with a console prototype of the Recycle Bin and file calls. The application code of this plan was not built.

## The run, in this order

0. **Check again**: compute the preview again. If it is not equal to the one the user confirmed, stop. Then check the file names and create the folder.
1. **Prepare**: write every copy as `~$InfoPhoenix-<document id>.tmp` in the folder, with its bytes and date. Then open every file that will be deleted with
   `FileShare.None`. A bad copy, a full disk, no permission or a file open in Word all stop the run here, **with nothing deleted**.
2. **Replace**, one document at a time, in the order of the names: old file to the Recycle Bin, then rename the temporary file. About 30 ms for each file (verified).
   Only a file that the folder had at the start is deleted: one that appears meanwhile under the name of a missing document is not overwritten, and the run stops.
3. **Clean**: delete the files without a copy.

**The temporary files are the mark of an unfinished run.** While the folder has one **of a document of this collection**, "Indexar" refuses the collection and asks for
"Recriar documentos" again. A temporary file of another id (of a collection that was deleted) does not count and is never deleted: it can be the only visible copy of
that document.
A stored document that is missing from the folder still has its temporary file, so its copy cannot be removed. This covers the moment between the Recycle Bin and
the rename, a closed or killed Web, and also files that were already missing before the run.

- Error or stop in step 1: delete the temporary files, **except when the folder already had some at the start**. Those belong to an earlier unfinished run, and removing
  the mark would let "Indexar" remove copies.
- Error or stop in step 2: leave them. The next "Recriar documentos" overwrites them (`FileMode.Create`) and ends the job.
- Kill in step 1: nothing was deleted, but the collection must be recreated before the next "Indexar". Accepted.
- They are never indexed: `IndexAsync` already skips `~$`, and `.tmp` has no reader.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Mark of an unfinished run | The temporary files themselves. | A column in `Collections`: a migration for the same result. Finishing the job inside "Indexar": more code, and files not yet replaced would overwrite their copies. |
| Who runs it | `IndexingService`, as another kind of run. It already has one run at a time, the stop for delete and change of folder, the wait at the host stop, results and `Changed`. | A second background service with a lock between both. |
| When it is available | Only when nothing runs or waits, in any collection. The numbers in the dialog are then still true when it starts. | Its place in the queue: the folder can change for minutes after the confirmation. |
| During the run | `Start` ignores this collection (it is `Current`), so "Indexar todas" leaves it out and queues the others. "Indexar", edit and delete of the row are disabled. No "Parar". | |
| Files that did not change | Replaced like the others. The number in the dialog is simply every document file in the folder, as the ticket says, and a file damaged without a new date is repaired. | Leave them: faster, but the date does not prove that the content is the same. |
| "Changed" | The date of the file is not the date of its copy. It is what "Indexar" and the document page already call changed. | Comparing the content: reads every file before the dialog opens. |
| "Without a copy" | Files of a known type that are not a document of the collection (added after the last indexing). | |
| Collection with no documents | Same as a document without a copy: "index first". Otherwise it would delete the whole folder and write nothing. | |
| Recycle Bin | `IFileOperation` with a progress sink, by COM. | `SHFileOperationW` and `Microsoft.VisualBasic.FileIO.FileSystem`: see below. |
| Progress | "Preparando" without a number in step 1, "Recriando 3 de 20" in step 2. The result is the alert under the row, like the indexing. | |

## Recycle Bin (verified, unless it says otherwise)

- Flags: `FOF_SILENT | FOF_NOCONFIRMATION | FOF_ALLOWUNDO | FOF_NOERRORUI | FOF_NO_CONNECTED_ELEMENTS | FOFX_RECYCLEONDELETE` (`0x82454`). No window or prompt with normal,
  read-only, hidden, system and locked files. Works in an MTA thread, so in the thread pool.
- `PreDeleteItem` gets `TSF_DELETE_RECYCLE_IF_POSSIBLE` (`0x80`) only when the file goes to the Recycle Bin. On Windows 11 it was missing for a `\\localhost\C$` path and for a path above 260 characters,
  which Windows then deletes for good **without telling**. Returning `E_ABORT` leaves the file there.
- **The flag depends on the Windows.** On the CI runner (Windows Server 2025) `Accepts` was true for a path above 260 characters.
- **What happened is checked too.** `PostDeleteItem` gets the item made in the Recycle Bin, and null when the file was deleted for good (documented; tried on Windows 11
  with a normal file, a long path and a share path). Without `allowForGood`, `Delete` also throws when the file is gone and there is no item: that one file is deleted,
  but the run stops there: `Unfinished` for a document, `DeletedForGood` for a file without a copy (all documents are back, and there is no mark). The test looks
  for the deleted file in the Recycle Bin.
- **After such a deletion Windows is not believed again**: `Accepts` returns false until the Web starts again (one field of the singleton `RecycleBin`; tried with a
  copy that lets Windows delete without the flag). The next dialog says "para sempre", and with that consent the run ends. Without this, each new run would stop at
  the next file and delete again what the run before wrote.
- So one call serves both needs. `Accepts` always returns `E_ABORT`: a dry run, about 20 ms. `Delete` returns it only when the file would be lost and the user did not confirm that.
- Any error from `PreDeleteItem` ends the whole operation, and success codes do not skip the file: **one operation for each file**.
- The preview asks for two files, the largest and the one with the longest name. If one is not accepted, the dialog says "para sempre".
- A locked file returns `S_OK` from `PerformOperations`: the real result is the `hrDelete` of `PostDeleteItem` (`0x80270027`).
- **Not verified**: Recycle Bin turned off in Windows, a file too large for it, and a removable drive. The flag is expected to be missing too. See "By hand".
- `Microsoft.VisualBasic.FileIO.FileSystem` works in `net11.0` without WinForms, and a locked file threw an exception without a dialog. But it deleted the file of the network path for good without
  telling, and it cannot answer before the confirmation. `SHFileOperationW` has no callback for each file either (not tried).

## Files that cannot be deleted

- **Read-only**: deleted like the others. The new file is not read-only (the attribute is not stored).
- **Open in Word or another program**: found in step 1 with `FileShare.None`, also when the other program only reads. The user reads its name, and nothing changed.
- `~$` files of Office, other types and subfolders are not touched.

## API

```csharp
// Documents
public class RecycleBin {                                             // virtual, so that a test can fail in the middle
    public virtual bool Accepts(string path);
    public virtual void Delete(string path, bool allowForGood);      // IOException when the file is still there
}
RawDocumentFile: Task WriteToAsync(string path, CancellationToken);   // FileMode.Create, decompress, close, then LastWriteTimeUtc
DocumentStore:   Task<RawDocumentFile?> FindCopyAsync(Guid documentId, …);
DocumentReaders: bool IsDocumentName(string fileName);                // no Path.GetInvalidFileNameChars(), and Find(fileName) is not null

// Indexing
public enum RecreationError { CollectionNotFound, NotIndexed, FolderUnavailable, Outdated, CopyUnusable, NotWritten, FileInUse, Unfinished, NotDeleted, DeletedForGood, Unexpected }
public sealed record RecreationPreview(string DirectoryPath, int ToDelete, int WithoutCopy, int Changed, bool UsesRecycleBin) { public RecreationError? Error { get; init; } }
public sealed record RecreationResult(int Recreated) { public RecreationError? Error { get; init; } public string? FileName { get; init; } }

public sealed class DocumentRecreation(CollectionStore, DocumentStore, DocumentReaders, RecycleBin, ILogger<…>) {
    public static bool IsUnfinished(string directoryPath, IEnumerable<Guid> documentIds);   // "~$InfoPhoenix-<id>.tmp" of one of them
    public Task<RecreationPreview> PreviewAsync(Guid collectionId, …);
    public Task<RecreationResult> RunAsync(Guid collectionId, RecreationPreview confirmed, Action<int, int> report, CancellationToken);
}

IndexingService:  bool Recreate(Guid collectionId, RecreationPreview confirmed);   // false when anything runs or waits
IndexingProgress: bool IsRecreation = false                                        // new last parameter
IndexingResult:   RecreationResult? Recreation { get; init; }                      // set when the run was a recreation
IndexingError:    RecreationUnfinished
```

- `Recreate` works inside the lock and removes the old result of the collection. It shares with `StartNext` the code that sets `Current`, `_cancellation` and `Running`; the end of the run starts the queue, as today.
- `RunAsync` of the service: an exception of a recreation becomes `Recreation = new(0) { Error = Unexpected }`, and not "A indexação falhou".
- `IndexAsync` checks `IsUnfinished` after it loaded the rows of the collection, before it removes anything.
- The comparison in step 0 is the `==` of the records. It covers a new file, a new folder, another "Indexar", and a drive that was off when the dialog opened.
- A missing folder is a preview with zero files, not an error. `FolderUnavailable` is a folder that cannot be listed or created.
- The token is checked before each file in step 1 (result `Outdated`), step 2 (`Unfinished`) and step 3 (`NotDeleted`), never between the Recycle Bin and the rename. The host stop waits for one file, far below the 15 s of the Tray.
- Memory holds one copy. The disk needs room for all the documents once more; the old ones would still be in the Recycle Bin anyway.
- For #66: "create only the missing files" is steps 1 and 2 for the documents without a file, and `IsDocumentName` refuses the names of a `.bkp`. Not built now.

## Page

- `MudIconButton` with `Icons.Material.Filled.SettingsBackupRestore` and a tooltip, between edit and delete. Disabled when `deleting`, or while a run is in progress (`Current`; collections wait only then).
- Click → `PreviewAsync` → snackbar for an error, or `RecreateDocumentsDialog` (like `DeleteCollectionDialog`: the focus and Esc are "Cancelar") → `Recreate`. If it returns `false`, a snackbar.
- `IndexingMessage` formats and rates the new result (`Error` or `Success`). `_announcement` works as it is.

## Texts (`Strings.resx`, new)

| Key | Text |
|---|---|
| `Collections_Recreate` | Recriar documentos (tooltip and confirm button) |
| `Collections_Recreate_Label` | Recriar os documentos de {0} |
| `Collections_Recreate_Title` | Recriar os documentos de “{0}”? |
| `Collections_Recreate_Message` | Os documentos da pasta serão excluídos e, no lugar deles, serão gravadas as cópias guardadas no banco de dados. Subpastas e arquivos de outros tipos não mudam. |
| `Collections_Recreate_Folder` | Pasta: {0} |
| `Collections_Recreate_Delete_Zero` | Nenhum arquivo será excluído. |
| `Collections_Recreate_Delete_One` / `_Many` | {0} arquivo será excluído. / {0} arquivos serão excluídos. |
| `Collections_Recreate_WithoutCopy_Zero` | Nenhum arquivo está sem cópia no banco de dados. |
| `Collections_Recreate_WithoutCopy_One` | {0} arquivo não tem cópia no banco de dados e não será recriado. |
| `Collections_Recreate_WithoutCopy_Many` | {0} arquivos não têm cópia no banco de dados e não serão recriados. |
| `Collections_Recreate_Changed_Zero` | Nenhum arquivo mudou desde a última indexação. |
| `Collections_Recreate_Changed_One` | {0} arquivo mudou desde a última indexação e voltará à versão guardada. |
| `Collections_Recreate_Changed_Many` | {0} arquivos mudaram desde a última indexação e voltarão à versão guardada. |
| `Collections_Recreate_RecycleBin` | Os arquivos excluídos vão para a Lixeira do Windows. |
| `Collections_Recreate_ForGood` | A Lixeira do Windows não aceita estes arquivos: eles serão excluídos para sempre. |
| `Collections_Recreate_Preparing` | Preparando os documentos… |
| `Collections_Recreate_Progress` | Recriando {0} de {1} |
| `Collections_Recreate_ProgressLabel` | Progresso da recriação dos documentos |
| `Collections_Recreate_Busy` | Há uma indexação em andamento. Tente de novo quando ela terminar. |
| `Collections_Recreate_Done_One` / `_Many` | {0} documento recriado na pasta. / {0} documentos recriados na pasta. |
| `Collections_Recreate_Error_CollectionNotFound` | A coleção não foi encontrada. Ela pode ter sido removida. |
| `Collections_Recreate_Error_NotIndexed` | Há documentos sem cópia no banco de dados, ou a coleção ainda não foi indexada. Clique em "Indexar" primeiro. Nada foi excluído. |
| `Collections_Recreate_Error_FolderUnavailable` | Não foi possível abrir ou criar a pasta. Verifique se a unidade está conectada e se você tem acesso. Nada foi excluído. |
| `Collections_Recreate_Error_Outdated` | A pasta ou a coleção mudou depois da confirmação. Nada foi excluído. Tente de novo. |
| `Collections_Recreate_Error_CopyUnusable` | A cópia de “{0}” no banco de dados não pode ser usada. Nada foi excluído. |
| `Collections_Recreate_Error_NotWritten` | Não foi possível gravar “{0}” na pasta. Verifique se há espaço no disco e se você tem permissão. Nada foi excluído. |
| `Collections_Recreate_Error_FileInUse` | Não foi possível usar “{0}”. Se ele estiver aberto em outro programa, feche-o e tente de novo. Nada foi excluído. |
| `Collections_Recreate_Error_Unfinished` | A recriação parou em “{0}” e pode haver documentos faltando na pasta. As cópias continuam no banco de dados. Feche o arquivo, se estiver aberto, e clique em "Recriar documentos" de novo antes de indexar. |
| `Collections_Recreate_Error_NotDeleted` | Os documentos foram recriados, mas não foi possível excluir “{0}”, que não tem cópia no banco de dados. Clique em "Recriar documentos" de novo ou exclua o arquivo você mesmo. |
| `Collections_Recreate_Error_DeletedForGood` | Os documentos foram recriados, mas o Windows excluiu “{0}” para sempre, e não há cópia dele no banco de dados. Para guardar uma cópia dos outros arquivos, clique em "Indexar". |
| `Collections_Recreate_Error_Unexpected` | A recriação dos documentos falhou. As cópias continuam no banco de dados. Tente de novo; os detalhes estão em "Ver logs da aplicação" > "Web". |
| `Collections_Index_Error_RecreationUnfinished` | A última recriação dos documentos não terminou. Clique em "Recriar documentos" de novo e só depois em "Indexar". Nada foi removido da pesquisa. |

With zero files to delete, the dialog shows the message, the folder and `Delete_Zero` only. Otherwise the three counts and the line about the Recycle Bin. `ForGood` is a warning alert.

## Developer tasks (three commits)

1. **Files**: `RecycleBin`, `WriteToAsync`, `FindCopyAsync`, `IsDocumentName`. (AC: Recycle Bin, bytes and date)
2. **Run**: `DocumentRecreation`, `IndexingService.Recreate`, the refusal in `IndexAsync`, log. (AC: only known types, missing folder, no copy, errors, not while indexing)
3. **Page**: button, dialog, progress, messages, texts. (AC: confirmation, cancel, pt-BR)

## Test strategy

Almost all with a `RecycleBin` that moves the files to a temp folder. **One** test uses the real one, with a file of its own; if the CI machine has no Recycle Bin, it runs only locally.

- **Result**: changed, missing, read-only and extra files, plus a `.zip`, a `~$` file and a subfolder. The folder has the stored bytes and dates, and the next "Indexar" is only `Skipped`, with the same ids. Missing folder. Empty file.
- **Nothing deleted**: a document without a copy, no documents, a damaged copy, a file held open like Word does, a file added after the preview, names such as `..\a.txt`, `a.txt:b` and `a.exe`. The folder is the same as before, without temporary files.
- **Unfinished**: the fake fails in the second file, before and after moving it. "Indexar" is refused and the copies stay; "Recriar" again completes. Then the same with a failure in step 1 of the second run: the mark must still be there.
- **Guard**: `Recreate` during a run and with a queue returns `false`; `Start` during a recreation ignores that collection and queues the others; the host stop ends after the current file.
- **Preview**: the counts at 0, 1 and many. `StringsTests`: one text for each `RecreationError`.

**By hand**, with a temp data directory and folder: the dialog and the three results in the browser; a file open in Word; restore a file from the Recycle Bin; a kill of the Web in step 2, then "Indexar" and "Recriar"; the Tray's "Fechar" in the middle; a
collection in `\\localhost\C$\…` says "para sempre". For the owner, as it changes a Windows setting: turn off the Recycle Bin of a drive, open the dialog, read "para sempre", cancel, turn it on again.

## Security

- `FileName` can come from a `.bkp`: a name with a path or a stream, or of a type that InfoPhoenix does not index, is refused before anything is written. The log has paths and names, never content.
- No new endpoint. The folder is the one of the collection, and the dialog shows it.

## Risks

- **Recycle Bin off, or file too large**: if Windows gave the flag and still deleted for good, the dialog would be wrong. The check after the deletion then stops the
  run at the first such file, and the next dialog says "para sempre": one file for each start of the Web. Only the hand check answers whether that happens.
- **Size of the Recycle Bin**: when it is full, Windows removes its oldest items. A very large collection can push out other files of the user.
- **A change of folder after an unfinished run**: "Indexar" runs in the new folder and removes the copies of the missing documents. Accepted: the files that were not replaced
  are still in the old folder, the others are there as temporary files (and in the Recycle Bin, if it was used).
- **FAT and some network drives** keep dates with less precision: the next "Indexar" may read those files again. Nothing is lost.
- **The user deletes the temporary files by hand**: "Indexar" is allowed again, and removes the copies of the missing files.
- A truncated GZip is read without an error (verified); a changed byte is found. SQLite saves a copy whole or not at all, so there is no extra check.

No ADR: no new package, schema or external API. The project records such decisions in its plans.
