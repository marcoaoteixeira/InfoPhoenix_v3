# #13 – File logging and the "Ver logs" menu – plan

Ticket: [#13](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/13) · Epic: #11 · Stack: .NET 11
(`Nameless.InfoPhoenix.Web`, `Nameless.InfoPhoenix.App`) · Split: **BACKEND-ONLY** (one .NET developer) ·
UX spec: not needed · ADR: none.

## Goal

App and Web each write a daily log file, and the tray menu opens the latest one of either.
Out of scope: graceful shutdown and the "Fechar" label (#14); log viewer, log settings, log upload.

## Contract (log files)

| Item | Value |
|---|---|
| Folder | `%LOCALAPPDATA%\InfoPhoenix\logs\` |
| Web file | `web-<yyyyMMdd>.log`, then `web-<yyyyMMdd>_001.log`, … |
| App file | `win-<yyyyMMdd>.log`, then `win-<yyyyMMdd>_001.log`, … |
| Next file | Every day, or at 10 MB. The 14 most recent files of each application are kept. |

The App finds the Web log by folder and prefix. An older App may drive a newer Web, so from the first release on the folder and
the `web-` prefix must not change. The `INFOPHOENIX_URL=` line and the console logs of the Web stay as they are.

## Packages

Current stable versions on nuget.org, all Apache-2.0:

| Package | Version | Used by |
|---|---|---|
| `Serilog.Sinks.File` (brings `Serilog` 4.4.2) | 8.0.0 | App, Web |
| `Serilog.Extensions.Logging` | 11.0.1 | Web |

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Web integration | Serilog is **one more logging provider**, next to the default ones. Console logging does not change. | `Serilog.AspNetCore`: replaces all logging and brings a console sink, a settings reader and three more packages. |
| Log levels | `Logging:LogLevel` in `appsettings.json` stays the only source. The Serilog logger is set to `Verbose`, so it never filters on its own. | A `Serilog` section: a second place for levels. |
| Web logger lifetime | Created by the container from `AppPaths` and disposed with it. No static `Log.Logger`: tests run many hosts in one process, and they would share it. | Static logger set up at the top of `Main`. |
| Web log folder | New `AppPaths.LogsDirectory`: `logs` next to `data`. When `InfoPhoenix:DataDirectory` is set, `logs` **inside** that folder, so a test that isolates its data also isolates its logs. | A second configuration key: a test that forgets it writes to the user's folder. |
| Web crash | `AppDomain.CurrentDomain.UnhandledException` writes the exception to the log. This covers a migration failure (verified). A failure before `builder.Build()` ends, such as invalid JSON in `appsettings.json`, has no logger yet; the App log then has the exit code. | `try/catch` around the whole of `Main`: same result, more code. |
| Web start failure in the App log | `OpenWeb` logs the exception it already catches. `WebProcess` adds the **exit code** to its "ended without reporting its URL" message. stderr stays unredirected: the Web log has the details. | Redirect stderr: one more pipe to drain for a text the Web log already has. |
| Killed process | The file sink writes every event to the operating system at once (`buffered` defaults to `false`). Killing the Web lost no lines (verified). No async sink, no `buffered: true`. | – |
| File in use | A second Web on the same folder goes to `web-<date>_001.log` (verified), so `shared: true` is not needed. Readers can open the file while it is written if they share write access, as Notepad does. | `shared: true`: a system-wide mutex on every write. |
| Latest file | The highest **file name** for the prefix, ordinal order (`.` sorts before `_`). | Last write time: Windows may update it late in folder listings while the file is open. |
| Opening it | `Process.Start` with `UseShellExecute = true`. If `.log` has no program, Windows shows its picker or `Process.Start` throws; an exception becomes a notification and a log line. | Always start `notepad.exe`: not the default program (AC1). |
| App logger | `Program.Main` creates it after the single-instance check and passes it to `TrayApplicationContext`, with the logs folder. Tests pass their own. | Static `Log`: tests would share it. |
| App unhandled exceptions | Two one-line handlers in `Main` write them to the log. An exception on the UI thread no longer shows the WinForms error dialog; the App keeps running. | Leave them out: a tray crash would leave no trace. |

## Developer tasks (build order)

1. **Packages** – both versions in `Directory.Packages.props`, new `Logging` group; references in the two projects.
2. **Web `AppPaths.LogsDirectory`**, as decided above. Update the class summary (AC1).
3. **Web `Program.cs`** (AC1, AC3) – the provider before `Build()`, the crash handler right after it:

   ```csharp
   builder.Services.AddSingleton<ILoggerProvider>(sp => new SerilogLoggerProvider(
       new LoggerConfiguration()
           .MinimumLevel.Verbose() // Logging:LogLevel decides what is logged
           .WriteTo.File(Path.Combine(sp.GetRequiredService<AppPaths>().LogsDirectory, "web-.log"),
                         formatProvider: CultureInfo.InvariantCulture,
                         rollingInterval: RollingInterval.Day,
                         rollOnFileSizeLimit: true,
                         fileSizeLimitBytes: 10 * 1024 * 1024,
                         retainedFileCountLimit: 14)
           .CreateLogger(), dispose: true));
   ```

   ```csharp
   AppDomain.CurrentDomain.UnhandledException += (_, e) =>
       app.Logger.LogCritical(e.ExceptionObject as Exception, "The Web crashed.");
   ```

   Add an `outputTemplate` that includes `{SourceContext}`, as in the POC.
4. **`InfoPhoenixWebFactory`** – `builder.ConfigureLogging(logging => logging.ClearProviders())`. Without it the factory deletes
   its folder while the host is still closing the log file, and 36 failures appear (verified; with it, all tests pass).
5. **App `Logging/LogFiles.cs`** – `internal static class LogFiles` (AC1, AC2):
   - `DefaultDirectory`: the logs folder in the contract.
   - `CreateLogger(string directory)`: Serilog `Logger` for `win-.log`, same file options as the Web, `Information` level.
   - `FindLatest(string directory, string prefix)`: full path, or `null` when the folder or the file does not exist.
6. **App `WebProcess`** (AC3) – when stdout ends without the URL, wait for the process to exit and put the exit code in the
   exception message as hexadecimal (`0xE0434352` is an unhandled .NET exception). Read it in `StartAsync`, before `Stop()`, not
   in `OutputDataReceived`: there the process may already be disposed.
7. **App texts**:

   | Key | Text |
   |---|---|
   | `Tray_ViewLogs` | Ver logs da aplicação |
   | `Tray_ViewLogsWeb` | Web |
   | `Tray_ViewLogsWin` | Win |
   | `Tray_LogNotFound` | Ainda não há arquivo de log. |
   | `Tray_LogOpenFailed` | Não foi possível abrir o arquivo de log. |

8. **`TrayApplicationContext(string webPath, string logsDirectory, ILogger logger)`** (AC1–AC3) – menu: open, separator, logs
   submenu, separator, "Exit". Both items call one `OpenLog(prefix)`: no file → Information log line with the prefix and information balloon; exception → log and error
   balloon. `OpenWeb` logs its exception.
9. **App `Program.cs`** – `using var logger`, one "started" line with the App version, `Application.ThreadException` and
   `AppDomain.CurrentDomain.UnhandledException` handlers, new constructor arguments.
10. **Tests**, below.

## Test strategy

| AC | Test | Type |
|---|---|---|
| AC1 | `FindLatest`: picks the latest day; `_001` wins over the same day without suffix; ignores the other prefix and the old `infophoenix-*.log` files. | Unit |
| AC1 | Real Web started by `WebProcess`: `FindLatest(<data>\logs, "web-")` finds a file, readable while the Web runs, and its lines are still there after the kill. Guards the contract. | Integration (App.Tests) |
| AC1 | `AppPaths.LogsDirectory` with and without the override. | Unit (Web.Tests) |
| AC2 | `FindLatest` returns `null` for a missing folder and for an empty one. | Unit |
| AC3 | `TrayApplicationContext` with a Web path that does not exist: click "Abrir InfoPhoenix"; the exception is in the `win-` file of a temporary folder. | Unit |
| AC3 | Fake Web with `exit /b 1`: the exception message has the exit code. | Unit |
| AC3 | Real Web with a **folder** named `infophoenix.db` in the data directory: `GetUrlAsync` fails and the Web log has the `SqliteException`. | Integration (App.Tests) |
| Menu | Submenu texts and order (extend the existing test). | Unit |
| All | Both items open the file in the default program while it is being written; balloon when the `web-` files are removed; `.log` without a default program. | Manual (QA) |

Tests always pass a temporary folder; `LogFiles.DefaultDirectory` is only compared as a string, never read or written. The click test shows a real balloon for
a moment.

## Security

- Never log the control API key (#14), `Authorization` headers, environment variables or document contents.
- Keep EF Core's `EnableSensitiveDataLogging` off, so parameter values stay out of the log.
- Logs contain local paths and, in exceptions, the Windows user name. They stay in the user's own profile and are never sent.
- The menu opens only files found in the logs folder by fixed prefix.

## Risks

- **"Win" always has a file**: the App writes a line at startup, so the AC2 notification is only seen there if writing failed.
- **Logging fails silently**: if the folder cannot be written, Serilog drops the lines and the applications keep working. Accepted.
- **Merge with #14**: both change `WebProcess` and the tray menu.

No ADR needed: file logging and the logs folder are already recorded in `CLAUDE.md`, and the two packages are a local choice that
is easy to replace.
