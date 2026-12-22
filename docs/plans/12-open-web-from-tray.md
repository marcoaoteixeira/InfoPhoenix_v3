# #12 – Open the web application from the tray – plan

Ticket: [#12](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/12) · Epic: #11 · Stack: .NET 11
(`Nameless.InfoPhoenix.Web`, `Nameless.InfoPhoenix.App`) · Split: **BACKEND-ONLY** (one .NET developer) ·
UX spec: not needed · ADR: none.

## Goal

"Abrir InfoPhoenix" or a double-click on the tray icon starts the Web on demand and opens it in the default browser.
Out of scope: file logging and the logs menu (#13); graceful shutdown, bearer key and the "Fechar" label (#14).

## Contract (App → Web process)

| Item | Value |
|---|---|
| Executable | `web\Nameless.InfoPhoenix.Web.exe` next to the App. Environment variable `INFOPHOENIX_WEB_PATH` overrides it: full path to the exe; a relative path is resolved against the App's base directory. |
| Arguments | `--urls http://127.0.0.1:0` |
| Working directory | The folder of the Web executable |
| Web → App | One stdout line once Kestrel is listening: `INFOPHOENIX_URL=http://127.0.0.1:<port>`. Other stdout lines are logs and are ignored. |
| Startup failure | The process exits, or 30 s pass, before that line |
| Lifetime | The Web never outlives the App (`KillOnParentExit = true`) |

An older App may drive a newer Web, so from the first release on the prefix, the argument and the exe name must not change.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| "Started by the App" | **No special mode.** The App passes `--urls`; the Web always prints the URL line. `dotnet run` keeps its launch profile and just prints one extra line. Under `WebApplicationFactory` there is no address, so the value is empty; use `FirstOrDefault()`, not `First()`. | Flag or environment check in `Program.cs`: a second code path for nothing. |
| URL argument | Command line, which wins over any `ASPNETCORE_URLS` or `appsettings.json` value on the machine. | `ASPNETCORE_URLS` on the child: can be overridden by configuration. |
| Working directory | Set to the exe folder. The content root defaults to the working directory; from another folder a published Web answers `/` but returns 404 for every static asset (verified). | `ContentRootPath = AppContext.BaseDirectory` in the Web: breaks `dotnet run` and touches a file #6 also edits. |
| Output pipes | Redirect **stdout only** and keep reading it with `BeginOutputReadLine` for the life of the process, so the pipe never fills. stderr is not redirected, so it needs no draining. | Redirect both: one more pipe to drain and no use for it before #13. |
| One process | `WebProcess` keeps the startup `Task<string>`. Every call while starting or running gets the same task; a new process starts only when there is none or it has exited. This covers clicks during startup and a Web crash. All calls come from the UI thread, so no lock. | `SemaphoreSlim` or a state enum: not needed on one thread. |
| UI thread | `async void` handler in the tray context, without `ConfigureAwait(false)`; the WinForms context brings it back to the UI thread. It catches every exception and shows the notification. | `Invoke`/`BeginInvoke` plumbing. |
| Exit | Disposing the tray context disposes `WebProcess`, which **kills** the Web. `Program.Main` needs `using var context`, because `Application.Run` does not dispose it. #14 replaces the kill with a graceful stop. | Leave the Web running: orphan process. |
| App killed or crashed | `ProcessStartInfo.KillOnParentExit = true` (new in .NET 11): the operating system ends the Web with the App, where `Dispose` never runs. | A static port, so the next App finds the old Web: the port can collide with other software, and the App would still need a way to identify and stop the old process. Hand-written Windows job object: interop code for what the framework already does. |
| Single instance | Named mutex `Local\Nameless.InfoPhoenix.App` (one per Windows session), held for the life of `Main`. The second launch shows a short message box and exits, as in the POC. | `Global\` with the user's SID: only matters for one user in two sessions at once. |
| App texts | `Resources/Strings.resx` (neutral pt-BR, `<NeutralLanguage>pt-BR</NeutralLanguage>`) and a small static `Strings` class over `ResourceManager`. | `IStringLocalizer`: needs DI and packages the App does not have. |

## Development setup

Static assets are served from `bin` only in `Development`; in `Production` they return 404 unless the Web is published
(verified for `app.css`, `blazor.web.js` and the MudBlazor CSS). Add `Properties/launchSettings.json` to the App, with:

- `ASPNETCORE_ENVIRONMENT=Development` (inherited by the child process)
- `INFOPHOENIX_WEB_PATH=..\..\..\..\Nameless.InfoPhoenix.Web\bin\Debug\net11.0\win-x64\Nameless.InfoPhoenix.Web.exe`

Then `dotnet build InfoPhoenix_v3.slnx` and `dotnet run --project src/Nameless.InfoPhoenix.App` work from any folder. The App
project does not reference the Web, so build the solution first.

## Developer tasks (build order)

1. **Web `Program.cs`** – one statement just before `await app.RunAsync()` (AC1). Nothing else changes in the Web:

   ```csharp
   // Contract with the tray App, which reads this line from stdout.
   app.Lifetime.ApplicationStarted.Register(() => Console.WriteLine($"INFOPHOENIX_URL={app.Urls.FirstOrDefault()}"));
   ```

2. **App `Web/WebProcess.cs`** – `internal sealed class WebProcess(string executablePath, TimeSpan? startupTimeout = null) :
   IDisposable` with `Task<string> GetUrlAsync()` and `Dispose()`. The startup timeout defaults to 30 s; only tests pass
   it (AC1, AC2, AC3):
   - Start with the contract above plus `UseShellExecute = false`, `CreateNoWindow = true`, `RedirectStandardOutput = true`,
     `KillOnParentExit = true`.
   - A `TaskCompletionSource<string>` completes on the URL line and fails when `OutputDataReceived` delivers `null` (process
     ended). Await it with `WaitAsync(startupTimeout)`. On failure kill the process, so the next click starts clean.
   - `Dispose()` and a failed start call `Kill(entireProcessTree: true)` and wait up to 5 s for the process to end.
3. **App texts** – `Tray_Open` = "Abrir InfoPhoenix", `Tray_OpenFailed` = "Não foi possível abrir o InfoPhoenix.",
   `App_AlreadyRunning` = "O InfoPhoenix já está em execução. Veja o ícone na bandeja do sistema." (AC1, AC3, AC4)
4. **`TrayApplicationContext`** – takes the Web path; adds the open item, a separator, then the existing "Exit"; left
   double-click runs the same handler. Handler: get the URL, open it with `Process.Start` and `UseShellExecute = true`; on
   exception `ShowBalloonTip` with the error icon. Dispose `WebProcess`. (AC1, AC2, AC3)
5. **App `Program.cs`** – mutex, Web path resolution (`Path.GetFullPath(value, AppContext.BaseDirectory)`), `using` on the
   context. (AC4)
6. **`Properties/launchSettings.json`** for the App, as above.
7. **Tests**, below.

## Test strategy

| AC | Test | Type |
|---|---|---|
| AC1 | `WebProcess` starts the **real** Web exe from `src/.../bin/<Configuration>`; the URL starts with `http://127.0.0.1:` and `GET /` returns 200. Guards the whole contract. | Integration (App.Tests) |
| AC2 | Fake Web, a temporary `.cmd` that records each start in `starts.log`, echoes a fixed URL line and then waits: two calls without awaiting the first, and a later one, return the URL with a single start. | Unit |
| AC2 | Fake Web that prints the URL and exits: a later call starts a new process. | Unit |
| AC3 | Fake Web that exits without a URL, and a path that does not exist: `GetUrlAsync` throws. | Unit |
| Exit | After `Dispose()` the real Web no longer accepts connections. | Integration |
| App killed | Force-kill the App: the Web process ends too. No automated test, because it needs an intermediate parent process to kill. | Manual |
| All | Browser opening, notification, double-click, second launch, no console window, no Web process left after Exit; once with a published Web in `web\`. | Manual (QA) |

Test project notes (tried in a prototype):

- Reference the Web with `ReferenceOutputAssembly="false"` so it is built first, and set
  `ValidateExecutableReferencesMatchSelfContained=false` as Web.Tests does; otherwise the build fails with NETSDK1151.
- Set `InfoPhoenix__DataDirectory` to a temporary folder before starting the real Web. The child inherits it, and #6 will create
  a database at startup.

## Security

- The Web listens on `127.0.0.1` only. The UI has no authentication, so any local process can reach it (accepted in `CLAUDE.md`).
- The browser opens only a URL read from our own child process.
- `INFOPHOENIX_WEB_PATH` runs whatever it points to, with the user's own rights. Whoever can set it can already run code as the user.

## Risks

- **Slow first start**: nothing is shown while the Web starts, and each extra click opens one more tab (never one more process).
- **Merge with #6**: both edit the Web `Program.cs`; this change is one statement next to `RunAsync`.
- **Startup work in #6**: migrations that run before Kestrel listens count towards the 30 s limit.

No ADR needed: the process model, URL line and dynamic port are already recorded in `CLAUDE.md`.
