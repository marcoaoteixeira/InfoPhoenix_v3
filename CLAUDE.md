# InfoPhoenix v3

Local document manager (single user, one instance per user). Replaces the previous WPF version.
The user points to folders (collections); documents are indexed with Lucene and can be searched
and previewed.

## Language

- **Everything written** – code, comments, docs, specs, plans, ADRs, commit messages, artifacts – is in **English**.
- **Conversation with the user** is in **Portuguese (Brazil)**.
- **User-visible text** (UI, dialogs, validation, tooltips, `aria-label`, page titles) is in **Portuguese (Brazil)**
  and comes from `Resources/Strings.resx` via `IStringLocalizer<Strings>` – never hard-coded in Razor/C#.
  Code, identifiers, resource keys, comments and docs stay in English. The UI culture is fixed to `pt-BR`.

## Projects

| Project | Type | Role |
|---|---|---|
| `Nameless.InfoPhoenix.Web` | ASP.NET Core (Minimal API + Blazor/MudBlazor), .NET 11 | Main application at `http://127.0.0.1:<port>`. Blazor = user UI; Minimal API = control channel used by the App. |
| `Nameless.InfoPhoenix.App` | WinForms, .NET 11 | System tray icon (`NotifyIcon`). Starts/stops the Web process, backs up/restores the database, opens logs and the UI. Based on the POC (`poc/`). |

Each project has a mirrored test project: `src/<Project>` → `tests/<Project>.Tests`.

### App – tray context menu

Open InfoPhoenix · ─ · View application logs · Check for updates · ─ · Back up database ·
Restore database · ─ · Fechar

Backup/restore: stop Web → copy/restore SQLite (and the index, if applicable) → start Web.
Logs: both App and Web.

### Web – main features

- Document collections: create/edit (name, directory path, position/order).
- Index a collection's documents (Lucene).
- Search across all collections, results ordered by relevance; document preview.
- Settings: light/dark mode, themes, current version, misc info.
- TBD: AI integration (Copilot). Feature details are discussed before implementation.

## Stack

- .NET 11 (SDK 11.0.101 installed), C# with `Nullable` and `ImplicitUsings` enabled.
- Web: ASP.NET Core Minimal API + Blazor (Server interactivity) + **MudBlazor**; **EF Core** + **SQLite**; **Lucene.NET**.
- App: WinForms.
- **No `Nameless.*` packages**: everything is built from scratch inside this solution, only as needed.
  Packages come from nuget.org only (`nuget.config`, committed).
- Web is published **self-contained** (win-x64).

## Physical structure

```
src/        application projects (.csproj)
tests/      mirrored test projects (<Project>.Tests)
build/      build script, run locally and by the workflows
.github/    GitHub Actions workflows (`development.yml`: build and test each PR)
resources/  icons, images, libs, sample documents
docs/       specs, plans, ADRs and other documents Claude creates
poc/        POCs and experiments (not part of the main solution)
InfoPhoenix_v3.slnx   solution (slnx format)
```

## Conventions

- **Central Package Management**: versions only in `Directory.Packages.props`; `PackageReference` without `Version`.
  Shared properties in `Directory.Build.props`.
- New projects must be added to `InfoPhoenix_v3.slnx` (`dotnet sln add`).
- Tests: xUnit v3 on Microsoft.Testing.Platform (opted in via `global.json`). Write tests alongside the change.
- `Directory.Build.props` enables analyzers with `TreatWarningsAsErrors`; code style comes from `.editorconfig`
  (K&R braces, `Program.Main` style – no top-level statements).
- Documents (specs/plans/ADRs) go in `docs/`.
- `.gitignore`, `.gitattributes` and similar files are provided by the user – do not create/change them unless asked.
- Git: never commit or push without an explicit request.
- **No direct pushes to `main`**: every change goes through a branch (`<type>/<short-description>`, e.g.
  `feat/collections-crud`) pushed to `origin`, then a pull request into `main`.
- **Every commit message follows [Conventional Commits](https://www.conventionalcommits.org/)**
  (`feat:`, `fix:`, `docs:`, `chore:`, `refactor:`, `test:`, `build:`, `ci:` …, optional scope, e.g. `feat(web): …`).
- **Work tracking**: features are tracked in the GitHub Project **"InfoPhoenix v3"**
  (owner `marcoaoteixeira`, repository `InfoPhoenix_v3`).

## Commands

```powershell
dotnet build InfoPhoenix_v3.slnx
dotnet test --solution InfoPhoenix_v3.slnx
./build/build.ps1                                    # restore, Release build and all tests, as on GitHub
./build/check.ps1                                    # the same on a clean checkout of the last commit: run it before a push
dotnet run --project src/Nameless.InfoPhoenix.Web   # use the launch profile (Development): package static assets
                                                    # (MudBlazor, blazor.web.js) are only served in Development or after publish
dotnet run --project src/Nameless.InfoPhoenix.App   # build the solution first: the App does not reference the Web.
                                                    # INFOPHOENIX_WEB_PATH overrides the Web exe path (set by the launch profile)
```

## POC lessons (`poc/README.md`)

The POC hosted Web and tray **in the same process** (.NET 10, single-file). v3 splits them into two
projects, but the lessons still apply:

- Blazor in a `WinExe` project: `blazor.web.js` is not registered (SDK target requires `OutputType=Exe`).
  See `poc/src/InfoPhoenix.Poc/build/SingleFileStaticAssets.targets`.
- `PublishSingleFile` leaves `wwwroot` and `*.staticwebassets.endpoints.json` out of the bundle; the POC's
  targets file injects them before `_ComputeFilesToBundle` and uses `IncludeAllContentForSelfExtract`
  (`ContentRoot = AppContext.BaseDirectory`).
- Native AOT and trimming are not supported by Blazor Server.
- Kestrel must listen on `127.0.0.1` only.
- POC logging: Serilog in `%LOCALAPPDATA%\InfoPhoenix\logs\` (daily rolling).

## Decisions

- **Free port** (avoid collisions): Web listens on `http://127.0.0.1:0`; once started, it writes the actual
  URL as one stdout line (e.g. `INFOPHOENIX_URL=http://127.0.0.1:54321`), which the App reads from the child process.
- **Web is `OutputType=Exe`**, started by the App with `CreateNoWindow=true` / `UseShellExecute=false`
  (avoids the `blazor.web.js`-in-`WinExe` issue seen in the POC). The App owns the process lifecycle.
- **Control API protection – per-run shared key**: on each Web start the App generates a random key
  (32 bytes) and passes it to the Web via `INFOPHOENIX_CONTROL_KEY`, an environment variable of the child process only. Control calls
  send `Authorization: Bearer <key>`; Web compares in constant time. No `/connect/token` endpoint, no JWT.
  Applies to the control API only (`POST /api/control/shutdown`); the Blazor UI is not covered.
- **Updates**: the App queries the GitHub API for the repository's latest release. Release version
  (semver tag) greater than the installed one → update available.
- **Applying updates – Web only**: the App downloads the Web release asset, stops the Web, replaces its
  binaries, then starts it again. The App itself has **no auto-updater**; when it needs a new version, the
  user updates it manually. Consequences:
  - Releases ship the Web as its own asset (separate from the App).
  - The control API (App ↔ Web) must stay backward compatible, since an older App may drive a newer Web.
  - The version compared against the latest release is the installed **Web** version.
- **Update safety**: the downloaded asset is verified against a SHA-256 checksum published with the release;
  the previous Web version is kept so the App can roll back if the new one fails to start.
- **Install layout** – everything under `%LOCALAPPDATA%\InfoPhoenix\`:

  ```
  %LOCALAPPDATA%\InfoPhoenix\
  ├─ Nameless.InfoPhoenix.App.exe   App (root, updated manually)
  ├─ web\                           Web binaries (replaced by updates)
  ├─ web.previous\                  previous Web version (rollback)
  ├─ data\                          SQLite database, Lucene index, ui-preferences.json
  ├─ logs\                          daily logs (Serilog): win-*.log (App), web-*.log (Web)
  └─ backups\                       database backups
  ```

## Open decisions

- None at the moment.
