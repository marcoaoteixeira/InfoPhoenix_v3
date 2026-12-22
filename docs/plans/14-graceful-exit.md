# #14 – "Fechar" stops the Web and the tray – plan

Ticket: [#14](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/14) · Epic: #11 · Stack: .NET 11
(`Nameless.InfoPhoenix.Web`, `Nameless.InfoPhoenix.App`) · Split: **BACKEND-ONLY** (one .NET developer) ·
UX spec: not needed · ADR: none.

## Goal

"Fechar" asks the Web to stop, kills it if it does not, and ends the App.
Out of scope: updates, backup and restore, and any other control API call.

## Contract (control API)

| Item | Value |
|---|---|
| Key | Environment variable `INFOPHOENIX_CONTROL_KEY`, set on the Web process only. 32 random bytes in hexadecimal, new on every Web start. |
| Request | `POST /api/control/shutdown`, header `Authorization: Bearer <key>`, no body |
| 202 | The key matches. Empty body; the Web stops after sending it. |
| 401 | Missing or wrong key, or the Web was started without one. `ProblemDetails` body; the Web keeps running. |

The change is additive. An older App may drive a newer Web, so from the first release on the variable, the route, the header and
the 202 must not change. If the call fails for any reason, such as a 404 from an older Web, the App kills the Web.

## Decisions

"Verified" means tried in a prototype with the real Web.

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Shutdown time | **No change to `HostOptions.ShutdownTimeout`.** With one and with three Blazor pages open in Edge, the Web exits about 60 ms after the call (46 ms with none): open circuits do not hold it (verified). | A shorter timeout in the Web: solves a problem that does not exist. |
| 401 body | `Results.Problem(statusCode: 401)`. **Not `Results.Unauthorized()`**: its empty body makes `UseStatusCodePagesWithReExecute` run the POST again on `/not-found`, where antiforgery turns it into a **400** (verified). | Skip-status-pages metadata: more to know for the same result. |
| No key configured | Always 401, also for `Bearer ` with an empty key. This is the case in `dotnet run` and most tests. | Do not map the endpoint: a second case (404) to explain and test. |
| Reading the key | `IConfiguration["INFOPHOENIX_CONTROL_KEY"]`, which reads the environment variable and lets tests use `UseSetting`. | `Environment.GetEnvironmentVariable`: tests would share a process-wide value. |
| Response before the stop | Call `StopApplication()` and return 202. Kestrel finishes the request first (verified). | Delay the stop in a background task. |
| Where the call goes | `WebProcess.StopAsync()`: it already has the process, the URL and the key. No client class. | `ControlClient` class: one method, one caller. |
| Web still starting | **Wait for the start to finish, then ask it to stop.** Normally about 1 s, at most the existing 30 s startup limit. Killing the Web during the first migration leaves EF Core's lock row in SQLite, and every later start then waits on it forever (verified). | Kill at once: can make the application unusable. |
| Time limit | 5 s for the request and the process exit together, then kill. It does not include a pending start. | One limit for everything: could kill during a migration. |
| Proxy | `SocketsHttpHandler { UseProxy = false }`. With `HTTP_PROXY` set, the call still works (verified). | Default handler: depends on the machine's settings. |
| Icon and repeated clicks | Hide the icon first. The menu goes with it, so nothing more can be clicked and no "closing" flag is needed. | Disable the menu items: more code, and the icon stays. |
| "Abrir" still pending when closing | `OpenWeb` does not open the browser if the icon is no longer visible. | Leave it: opens a page of a Web that is stopping. |
| Dispose | Unchanged: still kills whatever is left. | – |

## Developer tasks (build order)

1. **Web `Infrastructure/ControlApi.cs`** – static class with `MapControlApi(this WebApplication app)`, called in `Program.cs` after
   `MapRazorComponents` (AC1, AC3):

   ```csharp
   app.MapPost("/api/control/shutdown", (HttpContext context, IConfiguration configuration, IHostApplicationLifetime lifetime) => {
       var key = configuration["INFOPHOENIX_CONTROL_KEY"];

       if (string.IsNullOrEmpty(key) || !CryptographicOperations.FixedTimeEquals(
               Encoding.UTF8.GetBytes(context.Request.Headers.Authorization.ToString()),
               Encoding.UTF8.GetBytes($"Bearer {key}"))) {
           // With a body: an empty 401 would be re-executed as a page and end as 400.
           return Results.Problem(statusCode: StatusCodes.Status401Unauthorized);
       }

       lifetime.StopApplication();

       return Results.Accepted();
   });
   ```

2. **App `WebProcess`** (AC1, AC2) – new optional constructor argument `TimeSpan? stopTimeout` (5 s; only tests pass it).
   `StartAsync` creates the key with `RandomNumberGenerator` and sets it in `StartInfo.Environment`, never in the App's own
   environment. Then:

   ```csharp
   public async Task StopAsync() {
       if (_process is null or { HasExited: true }) {
           return;
       }

       try {
           // Killing the Web while it migrates the database would leave the migration lock behind.
           var url = await _url!;

           using var timeout = new CancellationTokenSource(_stopTimeout);
           using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false });
           client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _controlKey);

           using var response = await client.PostAsync(new Uri($"{url}/api/control/shutdown"), content: null, timeout.Token);
           response.EnsureSuccessStatusCode();

           await _process.WaitForExitAsync(timeout.Token);
       }
       finally {
           Stop();
       }
   }
   ```

   It throws when the Web had to be killed; either way the Web is gone when it ends.
3. **App texts** – `Tray_Close` = "Fechar", replacing the literal "Exit".
4. **`TrayApplicationContext`** (AC1, AC2) – "Fechar" runs an `async void` handler: hide the icon, `await _webProcess.StopAsync()`,
   log an exception as a warning, `ExitThread()`. `OpenWeb` returns after getting the URL if the icon is hidden.
5. **Tests**, below.

## Test strategy

| AC | Test | Type |
|---|---|---|
| AC1 | B1 Real Web running: after `StopAsync`, checked before any `Dispose`, its log has "Application is shutting down" (a killed Web never writes it) and the URL refuses connections. | Integration (App.Tests) |
| AC3 | B9 Same test, before stopping: a POST without the key gets 401 and `GET /` still returns 200. | Integration (App.Tests) |
| Security | B10 Same test: the key is not in the Web log. | Integration (App.Tests) |
| AC1 | B2 Real Web, `StopAsync` while it is still starting: the start succeeds, same log line, and a later `GetUrlAsync` starts it again. | Integration (App.Tests) |
| AC1 | B3 Fake Web pointing to a stub that answers 202, then exits by itself after about 2 s: `StopAsync` waits and does not kill it. The request line and the `Bearer` header with 64 hexadecimal characters are checked. | Unit |
| AC1 | B4 Stub that never answers, `stopTimeout` of 1 s: `StopAsync` throws `OperationCanceledException` and the fake is dead. | Unit |
| AC1 | B11 Stub that answers 404: `HttpRequestException` and the fake is dead. | Unit |
| AC1 | B5 Click "Fechar" with a running fake Web and a call that fails: `ThreadExit` raised, icon hidden, warning in the App log, fake dead. | Unit |
| AC2 | B6 Click "Fechar" with no Web started: `ThreadExit` raised and the icon not visible. The menu text test is updated. | Unit |
| AC2 | B7 Fake Web that has already exited: `StopAsync` returns without an exception. | Unit |
| AC3 | B8 `WebApplicationFactory`. Key set with `UseSetting`: no header, wrong key, truncated key, key plus one character, `Basic` scheme. No key: no header, `Bearer ` with nothing after it. Each gets 401 as `application/problem+json`, and `ApplicationStopping` is not cancelled. | Integration (Web.Tests) |
| All | "Fechar" with browser tabs open, right after "Abrir InfoPhoenix", after ending the Web in Task Manager; then no `Nameless.InfoPhoenix.*` process left. | Manual (QA) |

The log assertion matters: without it, a broken shutdown call would go unnoticed, because the kill also ends the Web.

Test the correct key only with the real Web, as above. `WebApplicationFactory` does not finish the request before stopping the
host, so there the same call returned 500 instead of 202 (tried).

Not automated: `OpenWeb` not opening the browser after "Fechar". A test of it would open a browser if the check broke.

Deviation from the tasks above: `FakeWeb.Dispose` now retries deleting its folder. A child process of a killed fake could still
hold it, which made a full test run fail once.

## Security

- The key is never logged, by either side: no request headers, environment or `StartInfo` in log messages.
- The key is not on the command line, where other programs can see it. A program running as the same user can still read the
  environment of the Web process; accepted, because it could also just kill it.
- Other web sites cannot call the endpoint: they do not know the key. This also covers DNS rebinding.
- Processes the Web starts would inherit the variable. It starts none today.

## Risks

- **Migration lock**: "Fechar" no longer causes it, but the App being killed, Windows shutting down or the 30 s startup limit can
  still end the Web during a migration. Not part of this ticket; it deserves its own.
- **Closing while the Web is stuck starting**: the icon disappears at once, but the App may take up to 30 s to end. Opening the App
  again in that time shows "já está em execução".
- **Browser tabs left open** show the reconnect message after the Web stops. Expected.
- **Longer work in the Web** (indexing) can later exceed 5 s and be killed. That feature must react to the host stopping.

No ADR needed: the control API and its key are already recorded in `CLAUDE.md`.
