# #64 – Back up the database from the tray – plan

Ticket: [#64](https://github.com/marcoaoteixeira/InfoPhoenix/issues/64) (epic #62 "Backup & Restore") ·
Stack: .NET 11, WinForms (`Nameless.InfoPhoenix.Tray`) · Split: **BACKEND-ONLY** (one .NET developer) ·
UX spec: not needed (one menu item and standard dialogs, texts below) · ADR: none.

"Verified" means tried in a prototype outside the repository, not in the Tray itself.

## Another folder for tests and hand checks

The Tray reads the variable the Web already understands, `InfoPhoenix__DataDirectory` (a full path). The Web started by the Tray inherits it, so one variable moves
both, and `WebProcess` does not change for it.

| | Default, in `%LOCALAPPDATA%\InfoPhoenix` | With the variable set to `X` |
|---|---|---|
| Database | `data\infophoenix.db` | `X\infophoenix.db` |
| Logs (Tray and Web) | `logs` | `X\logs` |
| Backups | `backups` | `X\backups` |

```powershell
dotnet build InfoPhoenix.slnx
$env:InfoPhoenix__DataDirectory = "<your temp folder>"   # always set it before starting the Tray
dotnet run --no-build --project src/Nameless.InfoPhoenix.Tray
```

One Tray runs per Windows session. If "O InfoPhoenix já está em execução" appears, the user's own Tray is open: do not stop it, ask.

## Copy method

A 4.0 GB database, with the last 400 MB only in the `-wal` of a killed process (verified, same SSD):

| | `BackupDatabase` (chosen) | Checkpoint and `File.Copy` | `VACUUM INTO` |
|---|---|---|---|
| Time | 25 s | 6 s | 22 s |
| Data of the `-wal` included, result is one file | yes | yes | yes |
| Still in WAL mode after a restore | yes | yes | **no**: EF Core sets it only when it creates the database |
| Another process reading or writing | complete copy | the checkpoint returns `busy = 1` **without an exception**; not checking it can lose data in silence | complete copy |
| Memory, extra disk space | 30 MB, none | 28 MB, none | 31 MB, none |

- `BackupDatabase` is one call, and a consistent copy whatever else has the file open. It is slower only with several GB, in the background.
- This corrects the approved plan (checkpoint, then copy) and the expectation that a busy database is a failure: the copy is complete, so it is a success.
  A database locked for exclusive use does fail, at once ("database is locked", verified).
- An error in the middle, a locked database and a file that is not a database throw `SqliteException` and leave only the temporary file, which can be deleted (verified).

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| No partial `.bkp` | Copy to `<name>.bkp.tmp` in the chosen folder, rename at the end, delete it on failure. A Tray killed in the middle leaves the `.tmp` and its `-journal`; the database is not affected. | A temporary folder on another drive: the last step would be a copy again. |
| Was the Web running? | `WebProcess.IsRunning`, read after the folder is chosen. It includes a Web that is starting, and not one that crashed. | A flag in the tray context. |
| Web that does not stop | `StopAsync` kills it and throws. Log the warning, as "Fechar" does, and go on: the copy includes the `-wal`. | Fail the backup: nothing is wrong with the data. |
| Blocked menu | `ContextMenuStrip.Enabled = false` disables every item, also for `PerformClick` (verified). It is also the "busy" flag: `OpenWeb` returns when it is false, which covers the double click. | A flag and one `Enabled` for each item. |
| Open pages | When the Web was running, the page opens again after the user closes the message, also after a failed backup. The old tab keeps trying the old port and says "Tente novamente ou recarregue a página", which never works. The Web only runs because the user opened it, so the cost is at most one extra tab. | Only saying it: the user is left with a dead page. Same port again: contradicts "Free port" in `CLAUDE.md`. |
| Progress | A balloon and the text of the icon. Windows can hide balloons ("Não incomodar"); the text stays. | A progress window. |
| Message in front | The owner is a hidden `Form { TopMost = true }`: the message is above the other windows (verified). | No owner: it can open behind them, because the click was minutes ago. |
| `backups` folder | Created before the dialog, which otherwise opens in "Documentos" (verified). After "Cancelar" an empty `backups` may remain; it is part of the install layout. | Delete it on cancel: code for an empty folder. |
| Tests without dialogs | One small interface, `IDesktop`, with a fake in the tests. It also opens the browser, so tests never do. | A mocking package. |

## API

```csharp
// AppPaths.cs – replaces LogFiles.DefaultDirectory
internal sealed class AppPaths(string? dataDirectory) {   // Program: Environment.GetEnvironmentVariable("InfoPhoenix__DataDirectory")
    public string DatabasePath { get; }
    public string LogsDirectory { get; }
    public string BackupsDirectory { get; }
}

// Data/DatabaseBackup.cs – no UI, no Web. #66 can call it to save the current database.
internal static class DatabaseBackup {
    public static string Create(string databasePath, string folder);   // full path of the .bkp; throws and leaves nothing
}

// IDesktop.cs, Desktop.cs
internal interface IDesktop {
    string? ChooseFolder(string title, string initialFolder);          // null: cancelled
    void ShowMessage(string text, MessageBoxIcon icon);
    void Notify(NotifyIcon icon, string text, ToolTipIcon kind);       // balloon; no test shows a real one
    void Open(string target);                                          // today's Process.Start with UseShellExecute: browser and logs
}

// WebProcess
public bool IsRunning => _process is { HasExited: false };             // starting included

internal sealed class TrayApplicationContext(string webPath, AppPaths paths, IDesktop desktop, ILogger logger)
```

**`DatabaseBackup.Create`**

```csharp
var path = Path.Combine(folder, $"infophoenix_{DateTime.Now:yyyyMMdd_HHmmss}.bkp");   // with InvariantCulture
var temporary = path + ".tmp";

try {
    // Both closed before the rename. ReadWrite: never creates a missing database.
    using (var source = Open(databasePath, SqliteOpenMode.ReadWrite))
    using (var target = Open(temporary, SqliteOpenMode.ReadWriteCreate)) {
        source.BackupDatabase(target);
    }

    File.Move(temporary, path);
}
catch {
    if (File.Exists(temporary)) {   // File.Delete throws when the folder is gone, and would hide the real error
        File.Delete(temporary);
    }

    throw;
}
```

`Open` uses `SqliteConnectionStringBuilder` with `Pooling = false`; a pooled connection keeps the file open and the rename fails.

**`TrayApplicationContext.BackUpDatabase`** (`async void`, like `OpenWeb`)

1. Disable the menu; enable it and restore the text of the icon in `finally`.
2. No database file: `Backup_NothingToBackUp`, end.
3. Create `backups`, choose the folder. `null`: end.
4. Read `IsRunning`. Icon text and balloon. `StopWebAsync()`: the `try` and the warning of `Close`, now shared.
5. `await Task.Run(() => DatabaseBackup.Create(...))`. Log the path, or the exception as an error.
6. If it was running, `await GetUrlAsync()`. A failure is logged and adds `Backup_WebNotRestarted` to the message; it does not turn a good backup into a failure.
7. Show the message. Then, after `finally`, call `OpenWeb()` if the Web was started again.

An exception outside 5 and 6 is logged and shows `Backup_Failed`.

**`Desktop.ChooseFolder`**: `FolderBrowserDialog` with `Description = title`, `UseDescriptionForTitle = true` and `InitialDirectory`; "Selecionar pasta" right away returns
`backups` (verified). Not `SelectedPath`: it opens the folder above.

## Texts (`Strings.resx`)

| Key | Text |
|---|---|
| `Tray_Backup` | Fazer backup do banco de dados |
| `Backup_ChooseFolder` | Escolha a pasta para o backup |
| `Backup_InProgress` (balloon) | Fazendo backup do banco de dados. Uma mensagem avisará quando terminar. |
| `Backup_InProgressIcon` | InfoPhoenix – fazendo backup |
| `Backup_Succeeded` | Backup concluído.⏎⏎{0}⏎⏎Este arquivo contém os seus documentos, sem proteção: quem tiver acesso a ele pode ler todos. Guarde-o em um lugar seguro. |
| `Backup_Failed` | Não foi possível fazer o backup do banco de dados. Os seus dados não foram alterados.⏎⏎Verifique se há espaço livre e se você tem permissão para gravar na pasta escolhida. Os detalhes estão em "Ver logs da aplicação", "Tray". |
| `Backup_NothingToBackUp` | Ainda não há banco de dados para fazer backup. |
| `Backup_PagesReopen` | As páginas do InfoPhoenix que estavam abertas pararam de funcionar. Uma nova página será aberta ao fechar esta mensagem. |
| `Backup_WebNotRestarted` | O InfoPhoenix não pôde ser iniciado novamente. Use "Abrir InfoPhoenix" para tentar de novo. |

⏎ is a line break. `{0}` is the full path. One of the last two is added after a blank line when the Web was running. Icons: Information, or Error for `Backup_Failed`.

Menu: Abrir InfoPhoenix · ─ · Ver logs da aplicação · ─ · **Fazer backup do banco de dados** · ─ · Fechar.

## Developer tasks (three commits, the application works after each)

1. **Paths**: `AppPaths` with the variable, `Program`, `LogFiles`. First, because every later check depends on it.
2. **Copy**: package `Microsoft.Data.Sqlite` 11.0.1 under "Data" in `Directory.Packages.props` (always the version of EF Core), `DatabaseBackup`. (AC: complete copy, no partial file)
3. **Menu**: `IDesktop`, `WebProcess.IsRunning`, the menu item, `BackUpDatabase`, `StopWebAsync`, texts. (the other AC)

## Tests

- **`AppPaths`**: default folders (the test compares strings, it touches nothing); with a value, all three inside it.
- **`DatabaseBackup`**, with real SQLite files:
  - WAL mode, `wal_autocheckpoint = 0`, the writer still open with rows only in the `-wal`: the copy has all the rows, is in WAL mode, and is the only file in the folder. The name matches `^infophoenix_\d{8}_\d{6}\.bkp$`.
  - A failure in the middle: about 1 MB of blobs, then `FileStream.Lock(length / 2, 4096)` on the source. It throws, and the folder is empty (verified; replaces a full disk).
  - A missing database: throws, and it was not created.
- **`WebProcess.IsRunning`**: never started, starting, running, exited by itself, stopped.
- **`TrayApplicationContext`**, with `FakeWeb`, `HttpStub` and a fake `IDesktop`:
  - The menu, in order.
  - No database: message, no folder asked. Cancelled: the same process is still running, one start, menu enabled.
  - Web stopped: `.bkp` made, zero starts, nothing opened. Web running: two starts, one page opened, after the message.
  - The copy fails (chosen folder does not exist): error message and log, and the Web runs or not as before.
  - The Web cannot be asked to stop: the `.bkp` is made and the warning logged.
  - While the operation runs, every item is disabled, and "Abrir", "Fechar" and the double click do nothing.
- **Real Web**, inside `RealWebProcessTests` (it owns the variable, which is of the whole process): run, back up, the new URL answers, and the `.bkp` has the table `Collections`.

**By hand**, with the variable set: backup with the Web stopped, running, and in the middle of indexing `resources/sample_docs`; cancel; right-click and double-click during a backup of a database of some GB
(insert blobs in a table of your own); the message above a maximized window; the old tab and the new one; the Web killed in the Task Manager, by its id, before the backup.

## Security

- The `.bkp` holds the documents in readable form. The message says so; there is no encryption (epic).
- The log has the path of the file, never content. No new entry point; the control API does not change.
- The variable is set by the user's own account, like `INFOPHOENIX_WEB_PATH`.

## Risks

- **Full disk** was not tried for real: SQLite reports it as `SqliteException`, the same path as the read error tested. Also a USB stick in FAT32, which does not hold files above 4 GB.
- **USB stick removed in the middle**: the `.tmp` stays on it.
- **Time**: about 6 s for each GB on an SSD, more on a USB stick. The Web is not available meanwhile.
- **Indexing**: the file being read has 15 s to finish, then the Web is killed. The next "Indexar" goes on from there.

## For #71 (installer)

- The Tray needs the native `e_sqlite3.dll` (2 MB). `dotnet publish -r win-x64` puts it beside the exe, also with `PublishSingleFile`; without it the backup fails with `DllNotFoundException`
  (verified). Pack the whole output, not only the exe, or set `IncludeNativeLibrariesForSelfExtract`.
- #71 now installs the Tray and the Web in the same folder: they share this file and `Microsoft.Data.Sqlite.dll`, so both must stay in the same version.
- Without `-r`, the output has `runtimes\` with the library of every platform (52 MB). It matters only in development.

No ADR: a small library already used by the Web, and no change of structure or of data. The project records its decisions in the plans.
