# #66 – Restore the database and its files – plan

Ticket: [#66](https://github.com/marcoaoteixeira/InfoPhoenix/issues/66) (epic #62 "Backup & Restore") · Stack: .NET 11, WinForms (`Nameless.InfoPhoenix.Tray`)
and ASP.NET Core (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer) · UX spec: not needed (one menu item and standard dialogs, texts below) · ADR: none.

"Verified" means tried in a prototype outside the repository: the file steps in a console program, the endpoint in a copy of the Web of #65. The Tray flow was not built.

## The restore, in this order

All files are beside the database, in `data`. The chosen `.bkp` is only read by `File.Copy`: SQLite never opens it, so nothing is written beside it.

| | Step | If it fails |
|---|---|---|
| 1 | **Prepare**, with the Web still running: copy the `.bkp` to `infophoenix.db.restore` and check the copy | Message. The Web was not touched. |
| 2 | Stop the Web. Save the current database with `DatabaseBackup.Create` in `backups` | Message. The Web starts again if it was running. |
| 3 | **Replace**: `infophoenix.db` → `infophoenix.db.previous`, then `.restore` → `infophoenix.db` | **Undo** |
| 4 | Start the Web, which migrates the database | Stop the Web, **undo** |
| 5 | `POST /api/control/restore-files` | Stop the Web, **undo** |
| 6 | **Complete**: delete `.previous` | Stop the Web, **undo** |
| 7 | Message, then open the page | |

**A `.previous` file means that the restore did not finish.** While it exists, the Tray never starts the Web on the new database: `Undo` runs before "Abrir InfoPhoenix"
starts the Web, and at the start of a backup and of a restore. It only renames files, so it needs no disk space.
So a Tray killed at any point (the Web dies with it) goes back to the state before the restore, and no "Indexar" can remove copies of the restored documents. They are
still in the `.bkp`, which nobody changed. The user repeats the restore; files that were already created are kept and skipped.

- `Undo` runs at the start of an operation that then goes on: it shows `Restore_Undone` first.
- With no current database (new computer), step 2 saves nothing and `.previous` is an **empty** file. `Undo` then deletes the database.
- Verified, with and without a current database: a stop after each step, in the middle of step 3 and in the middle of `Undo`, with a killed process leaving data in the `-wal` of both
  databases. `Undo` always gave back the old rows, including those of the `-wal`, and left no other file.

### `-wal`, `-shm`, `-journal`

- The copy of step 2 is the last connection to the database, so its end moves the `-wal` into the file and deletes it, also after a killed Web (verified). If a `-wal` is still there, `Replace`
  throws before it renames anything. Another program with the database open makes the rename fail (verified).
  The same for `-wal`, `-shm` or `-journal` beside no database (one that was renamed by hand): nothing is deleted, the log names the files, and the restore fails.
- `Undo` deletes the three side files of the restored database **before** it renames `.previous`.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| How the previous one goes back | It stays beside, renamed. | Copy it from `backups`: needs space again, which can be missing just then, and a kill leaves no sign that the restore did not finish. |
| Check of the file | `PRAGMA quick_check(1)` is `ok`, and `__EFMigrationsHistory` has an `InitialCreate`. 4 GB: copy 3 s, check 5 to 8 s (verified, SSD). It finds a file cut in half, a zeroed page, a text file, an empty file and another database (verified). | A quick look first: more code to save seconds for a wrong file. |
| Read-only `.bkp` | `File.Copy` copies the attribute, and SQLite then leaves `-wal` and `-shm` beside the copy (verified). Set the attributes to `Normal`. | |
| Choosing the current database, or a file in `backups` | No special code. The dialog shows only `.bkp`, and the file is only read. | |
| Newer version | The Web decides, in the endpoint: `GetAppliedMigrationsAsync()` has one that `GetMigrations()` does not. `MigrateAsync` ignores it and the Web starts (verified), so the normal start stays as it is. | Refusing at the start: a new way for the Web not to start. |
| Older Web | It answers **400**, not 404 (verified: the page of status codes is executed again and asks for the antiforgery token). Any answer other than 200 and 409 is "did not work with it". | A message only for this case. |
| Block against indexing | None. The Web of step 4 has a new port that only the Tray knows, no page is opened before step 7, and nothing indexes by itself. | The guard of #65: another kind of run, for a case that cannot happen. |
| Missing files | One at a time: temporary file in the folder, then a rename without overwriting. | The two steps of #65: they exist because it deletes files. |
| First file that cannot be created | The collection stops there and the next one goes on. | Trying the others: on a full disk, each one fails after filling it again. |
| "Mark" of #65 on failure | Not used. It would refuse "Indexar" also after the folder is corrected, and after an undo it would block a collection of the old database. The temporary name is `~$InfoPhoenix-restore-<id>.tmp`, which is not a mark. The message warns, and the `.bkp` still has every document. | |
| Folder | Created only when there is something to write. A missing folder makes "Indexar" refuse the collection; an empty one would let it remove the documents. | |
| Document without a copy | Backup made after the update to #63 and before "Indexar", a file above 1 GB, or one that could not be read. Listed apart: restoring again does not bring it back. A damaged copy and a `FileName` refused by `IsDocumentName` count the same. | |
| Search index | Cleared last. During the restore nobody searches, and an undone restore keeps the index of the old database. A kill between the clearing and step 6 leaves it empty with the old database: the next "Indexar" reads everything again, and the message of `Undo` says so. | Clearing first: every undo would lose it. |
| `Collection.LastIndexedAt` | Set to `null`: the page says "Nunca" until the collection is indexed again, which shows what is left to do. The date of the backup would say that a collection that no search finds is indexed. | Keeping it. |
| Many collections in the message | The first 10 names of each list, then "e mais {0}". All of them go to the log. | |

## Contract: `POST /api/control/restore-files`

Same key as `shutdown` (`Authorization: Bearer <key>`), no body. **Additive**; from this version on it must stay compatible, because an older Tray may drive a newer Web.

| Status | Body | Meaning |
|---|---|---|
| 200 | `{ "notRecreated": ["Contratos"], "withoutCopy": ["Atas"] }` | Database accepted, missing files created, index cleared. Names of collections, in their order; one can be in both lists. |
| 401 | ProblemDetails | Wrong or missing key |
| 409 | ProblemDetails | The database is from a newer version. Nothing was changed. |
| other | any | Failed |

It answers only at the end, after minutes with a large backup. The Tray calls it **without a timeout**. It can be repeated (verified): the second call finds the files there.

## API

```csharp
// Web
DocumentRecreation: Task<(bool IsFailed, bool HasMissingCopy)> CreateMissingAsync(Collection collection);
CollectionStore:    Task ClearLastIndexedAtAsync(CancellationToken = default);
DocumentIndex:      void Clear();                                            // DeleteAll; the caller commits
ControlApi:         MapGroup("/api/control") with one endpoint filter for the key, shared by both routes

// Tray – Data/DatabaseRestore.cs: only files, no UI and no Web
internal static class DatabaseRestore {
    public static void Prepare(string backupPath, string databasePath);      // InvalidDataException: not usable. Deletes the copy when it throws
    public static void Replace(string databasePath);
    public static void Complete(string databasePath);
    public static bool Undo(string databasePath, ILogger? logger = null);    // true: there was an unfinished restore. Also deletes a ".restore"
}

IDesktop:    string? ChooseFile(string title, string filter, string initialFolder);   // OpenFileDialog, RestoreDirectory = true
             bool Confirm(string text);                                      // OKCancel, Warning, Button2; same topmost owner as ShowMessage
WebProcess:  Task<RestoredFiles> RestoreFilesAsync();                        // HttpRequestException with the StatusCode
internal sealed record RestoredFiles(IReadOnlyList<string> NotRecreated, IReadOnlyList<string> WithoutCopy);
```

- `CreateMissingAsync`: refuse a `DirectoryPath` that is not `Path.IsPathFullyQualified`; list the names in the folder once; first, for **every** missing document, no copy or a refused name → `HasMissingCopy`
  (also when the folder cannot be used, or the writing stops early); then for the others
  `CreateDirectory`, `WriteToAsync`, `File.Move`. `InvalidDataException` → `HasMissingCopy` and go on. `IOException` or `UnauthorizedAccessException` → log, `IsFailed`, stop. Delete the temporary file in `finally`; when even that fails (a file held by an antivirus or a sync program),
  log it, `IsFailed`, stop. What stays is `~$InfoPhoenix-restore-<id>.tmp`, not the mark of #65: "Indexar" is not refused.
  A document whose file is there is in no list, also in a collection that failed.
- Handler: check the version, `CreateMissingAsync` for each collection, `ClearLastIndexedAtAsync`, `Clear`, `Commit`, 200. Any other exception goes up (500), and the Tray undoes.
- `Prepare` creates the `data` folder, which does not exist on a new computer. A `SqliteException` of the check becomes `InvalidDataException`.
- `WebProcess`: `StopAsync` and `RestoreFilesAsync` share the code that makes the client with the key.

**Shared with the backup** (`TrayApplicationContext`). Take these out of `BackUpDatabase`; its tests must pass unchanged:

- `RunAlone(operation, failedText)`: disables the menu, calls `Undo`, runs the operation, shows its message, enables the menu, restores the icon, opens the page when the operation says so. The general `catch` is here.
- `RestartWebAsync(...)`: starts the Web if it was running, and adds `Backup_PagesReopen` or `Backup_WebNotRestarted` to the message.
- "Abrir InfoPhoenix" also disables the menu while the message of `Undo` is open: without that, a restore chosen there would have the Web started in the middle of it.

After a success the page always opens, and `Backup_PagesReopen` is added only if the Web was running before. After a failure in step 1 nothing opens: the pages still work.
A `.restore` that `Undo` cannot delete (held by another program) is logged and left: it blocks nothing, and the next `Prepare` deletes it first.

If `Undo` fails, the Web does not start and the message is `Restore_UndoFailed`; the next "Abrir InfoPhoenix" tries again.

## Texts (`Strings.resx` of the Tray)

| Key | Text |
|---|---|
| `Tray_Restore` | Restaurar banco de dados |
| `Restore_ChooseFile` | Escolha o backup para restaurar |
| `Restore_FileFilter` | Backup do InfoPhoenix (*.bkp)\|*.bkp (without the backslash) |
| `Restore_Confirm` | Restaurar este backup?⏎⏎{0}⏎⏎As coleções e os documentos atuais do InfoPhoenix serão substituídos pelos do backup. Antes disso, uma cópia dos dados atuais será salva na pasta "backups".⏎⏎Os documentos que faltarem nas pastas das coleções serão criados. Arquivos que já existem não mudam. |
| `Restore_InProgress` (balloon) | Restaurando o banco de dados. Isto pode levar alguns minutos. Uma mensagem avisará quando terminar. |
| `Restore_InProgressIcon` | InfoPhoenix – restaurando backup |
| `Restore_Succeeded` | Restauração concluída. As coleções e os documentos são os do backup.⏎⏎Indexe as coleções de novo: até lá, a pesquisa não encontra os documentos. |
| `Restore_NotRecreated` | Não foi possível criar todos os documentos na pasta destas coleções:⏎{0}⏎⏎Antes de indexar cada uma delas, corrija a pasta e restaure este backup outra vez: só os arquivos que faltam serão criados. Se essa pasta não puder mais ser usada neste computador, mude a pasta da coleção para uma pasta vazia e clique em "Recriar documentos" (isso não vale para as coleções que também estão na lista de documentos sem cópia). Indexar antes remove do banco de dados os documentos que faltam na pasta. |
| `Restore_WithoutCopy` | Estas coleções têm documentos que faltam na pasta e não têm cópia no backup:⏎{0}⏎⏎Se você ainda tiver esses arquivos, coloque-os na pasta logo antes de clicar em "Indexar". |
| `Restore_More` | e mais {0} |
| `Restore_NotUsable` | O arquivo escolhido não é um banco de dados do InfoPhoenix ou está danificado. Nada foi alterado. |
| `Restore_NotCopied` | Não foi possível copiar o backup escolhido. Nada foi alterado.⏎⏎Verifique se há espaço livre e se você tem acesso ao arquivo. Os detalhes estão em "Ver logs da aplicação", "Tray". |
| `Restore_NotSaved` | O backup não foi restaurado, porque não foi possível salvar antes uma cópia dos dados atuais na pasta "backups". Nada foi alterado.⏎⏎Verifique se há espaço livre. Os detalhes estão em "Ver logs da aplicação", "Tray". |
| `Restore_NewerVersion` | Este backup foi feito por uma versão mais nova do InfoPhoenix. Atualize o InfoPhoenix e tente de novo.⏎⏎O InfoPhoenix voltou ao estado de antes da restauração. |
| `Restore_Failed` | Não foi possível restaurar o backup: o InfoPhoenix não funcionou com ele.⏎⏎O InfoPhoenix voltou ao estado de antes da restauração. Os detalhes estão em "Ver logs da aplicação". |
| `Restore_IndexAgain` (end of `Restore_Failed`, only when the Web had answered `restore-files` and `Complete` failed: the index is already empty) | Se a pesquisa não encontrar documentos, indexe as coleções de novo. |
| `Restore_Undone` | A última restauração foi interrompida e desfeita: o InfoPhoenix voltou ao estado de antes dela. Os documentos que ela já tinha criado nas pastas continuam lá.⏎⏎Para restaurar, use "Restaurar banco de dados" outra vez. Se a pesquisa não encontrar documentos, indexe as coleções de novo. |
| `Restore_UndoFailed` | A restauração falhou, e ainda não foi possível voltar aos dados de antes dela. O InfoPhoenix tentará de novo quando você clicar em "Abrir InfoPhoenix".⏎⏎Os detalhes estão em "Ver logs da aplicação", "Tray". |

⏎ is a line break. In `Restore_Confirm`, `{0}` is the full path; in the lists, one "• nome" per line. The parts are joined by a blank line: `Succeeded`, `NotRecreated`, `WithoutCopy`, `Backup_PagesReopen`.
Icons: Information; Warning when there is a list; Error for a failure; Information for `Undone`.

Menu: Abrir InfoPhoenix · ─ · Ver logs da aplicação · ─ · Fazer backup do banco de dados · **Restaurar banco de dados** · ─ · Fechar.

## Developer tasks (three commits, after #65 is merged into the branch)

1. **Web**: key filter for the group, `CreateMissingAsync`, `Clear`, `ClearLastIndexedAtAsync`, the endpoint. (AC: missing files, folder created, bytes and date, other collections go on, newer version)
2. **Files in the Tray**: `DatabaseRestore`. (AC: no old `-wal`, not a database, previous one back)
3. **Menu**: `RunAlone` and `RestartWebAsync` out of the backup, `IDesktop`, `RestoreFilesAsync`, `RestoreDatabase`, `Undo` before the Web starts, texts. (the other AC)

## Test strategy

- **Endpoint** (`RestoreFilesTests`): 401 without the key; 409 with an unknown migration, and then files, index and dates are unchanged; a folder with an existing (different) file, a missing one, one without
  a copy, a damaged copy and `..\evil.txt`; a missing folder; a missing folder with nothing to write (not created); `Q:\…`, a file in the place of the folder and a relative path, with a good collection after them; the
  second call gives the same answer; no temporary file is left. Then "Indexar" gives new entries with the same ids. The tests of `shutdown` pass unchanged.
- **`DatabaseRestore`**, with real SQLite files: the table of "Verified" above (stop after each step, with and without a current database, with `-wal`), each unusable file, a read-only `.bkp`, and the `.bkp` has the same bytes and no neighbours afterwards.
- **`TrayApplicationContext`**, with `FakeWeb` and `HttpStub`: cancel in each dialog (same process, no file); 200 with the Web stopped and running; the lists with 1, 10 and 11 names; 409; 400; a Web that does not start; `backups` that cannot be
  written (a file with that name), with the database unchanged; everything blocked meanwhile; a `.previous` left by a kill, then "Abrir", backup and restore; `Undo` that fails (hold `.previous` open).
- **Real Web** (`RealWebProcessTests`): back up, change, delete a document file, restore: the row and the file are back. A `.bkp` with only `InitialCreate` applied is migrated.

**By hand**, with `InfoPhoenix__DataDirectory` in a temp folder: the dialogs and messages above a maximized window; a restore on an empty data folder; a `.bkp` on a USB stick; kill the Tray, by its id, during step 5 with some
hundreds of documents, then open it; cancel; double-click meanwhile; "Indexar todas" after a success, and the search.

## Security

- The endpoint has the same key and the same loopback address as `shutdown`. The filter covers the group, so a new route cannot forget it.
- A `.bkp` decides where files are created: any full path the user can write to, network paths included. Accepted, it is the user's own file, and an existing file is never changed. `IsDocumentName` keeps each file inside
  the folder of its collection and to the types InfoPhoenix reads.
- The logs have names and paths, never content.

## Risks

- **Current database without a readable header**: it cannot be saved, so the restore refuses, as the ticket says (verified; a damaged page in the middle is saved without an error). The way out is to rename
  `infophoenix.db` by hand. The log has its path.
- **Disk space**: the backup and the current database once more each, plus the documents.
- **Start limit of 30 s** in `WebProcess`: a future migration that rewrites a large database would end as `Restore_Failed`. Nothing is lost.
- **"Indexar todas" right after a restore with failures**: in a folder that exists but could not be written, it removes the copies of the missing documents. The message says so, and the `.bkp` still has them.
- **"Recriar documentos" after a restore with failures**: when the folder comes back with its files, it would replace those changed since the backup and delete those that are not in it. So the message does not
  send the user there for a folder that can be corrected; it says to restore the same backup again, which only creates the missing files.
  For a folder that cannot be used on this computer (a new one without that drive), restoring again brings back the same path. There the message says to choose an empty folder and use "Recriar documentos",
  which deletes nothing in it. It excludes the collections of the second list, which "Recriar documentos" refuses.
- Each restore leaves one more `.bkp` in `backups`. Automatic removal is out of the scope of the epic.

## Decisions of the owner and of QA

- "Recriar documentos" (#65) does not change: a document that has neither a copy nor a file still makes it refuse the collection.
- The message for the collections that could not be recreated says to correct the folder and restore the same backup again, before indexing. This replaces the acceptance criterion of the ticket, "click
  Recriar documentos and only then Indexar".
  A folder that cannot be used again on this computer is the exception: change it to an empty one and use "Recriar documentos".

No ADR: no new package, schema or external system. The project records its decisions in the plans.
