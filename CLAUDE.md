# InfoPhoenix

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
| `Nameless.InfoPhoenix.Web` | ASP.NET Core (Minimal API + Blazor/MudBlazor), .NET 11 | Main application at `http://127.0.0.1:<port>`. Blazor = user UI; Minimal API = control channel used by the Tray. |
| `Nameless.InfoPhoenix.Tray` | WinForms, .NET 11 | System tray icon (`NotifyIcon`). Starts/stops the Web process, backs up/restores the database, opens logs and the UI. Based on the POC (`poc/`). |

Each project has a mirrored test project: `src/<Project>` → `tests/<Project>.Tests`.

### Tray – context menu

Open InfoPhoenix · ─ · View application logs · Check for updates · ─ · Back up database ·
Restore database · ─ · Fechar

Backup/restore: stop Web → copy/restore SQLite (and the index, if applicable) → start Web.
Logs: both Tray and Web.

### Web – main features

- Document collections: create/edit (name, directory path, position/order).
- Index a collection's documents (Lucene).
- Search across all collections, results ordered by relevance; document preview.
- Settings: light/dark mode, themes, current version, misc info.
- TBD: AI integration (Copilot). Feature details are discussed before implementation.

## Stack

- .NET 11 (SDK 11.0.101 installed), C# with `Nullable` and `ImplicitUsings` enabled.
- Web: ASP.NET Core Minimal API + Blazor (Server interactivity) + **MudBlazor**; **EF Core** + **SQLite**; **Lucene.NET**.
- Tray: WinForms.
- **No `Nameless.*` packages**: everything is built from scratch inside this solution, only as needed.
  Packages come from nuget.org only (`nuget.config`, committed).
- Web and Tray are published **self-contained** (win-x64), into one folder.

## Physical structure

```
src/        application projects (.csproj)
tests/      mirrored test projects (<Project>.Tests)
.github/    GitHub Actions workflows (`ci.yml`: build and test each PR that changes a relevant file;
            `release.yml`: publish a release from a tag)
build/      `pack.ps1`: publishes and packs the installer
resources/  icons, images, libs, sample documents
docs/       specs, plans, ADRs and other documents Claude creates
poc/        POCs and experiments (not part of the main solution)
InfoPhoenix.slnx      solution (slnx format)
```

## Conventions

- **Central Package Management**: versions only in `Directory.Packages.props`; `PackageReference` without `Version`.
  Shared properties in `Directory.Build.props`.
- New projects must be added to `InfoPhoenix.slnx` (`dotnet sln add`).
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
- **Work tracking**: features are tracked in the GitHub Project **"InfoPhoenix"**
  (owner `marcoaoteixeira`, repository `InfoPhoenix`).

## Commands

```powershell
dotnet build InfoPhoenix.slnx
dotnet test --solution InfoPhoenix.slnx
dotnet run --project src/Nameless.InfoPhoenix.Web   # use the launch profile (Development): package static assets
                                                    # (MudBlazor, blazor.web.js) are only served in Development or after publish
dotnet run --project src/Nameless.InfoPhoenix.Tray  # build the solution first: the Tray does not reference the Web.
                                                    # INFOPHOENIX_WEB_PATH overrides the Web exe path (set by the launch profile)
./build/pack.ps1 -Version 1.2.3                     # publishes and packs the installer into artifacts/releases
```

## POC lessons (`poc/README.md`)

The POC hosted Web and tray **in the same process** (.NET 10, single-file). This version splits them into
two projects, but the lessons still apply:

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
  URL as one stdout line (e.g. `INFOPHOENIX_URL=http://127.0.0.1:54321`), which the Tray reads from the child process.
- **Web is `OutputType=Exe`**, started by the Tray with `CreateNoWindow=true` / `UseShellExecute=false`
  (avoids the `blazor.web.js`-in-`WinExe` issue seen in the POC). The Tray owns the process lifecycle.
- **Control API protection – per-run shared key**: on each Web start the Tray generates a random key
  (32 bytes) and passes it to the Web via `INFOPHOENIX_CONTROL_KEY`, an environment variable of the child process only. Control calls
  send `Authorization: Bearer <key>`; Web compares in constant time. No `/connect/token` endpoint, no JWT.
  Applies to the control API only (`POST /api/control/shutdown`); the Blazor UI is not covered.
- **Releases**: pushing a tag `v<major>.<minor>.<patch>` whose commit is in `main` runs `release.yml`, which builds,
  tests, packs with [Velopack](https://velopack.io/) and creates the GitHub release. The tag gives the version of the
  installer and of both applications. The only installer offered is the `.msi` (per user, no administrator rights);
  there are no pre-release versions and no code signing. Never use a version twice.
- **Updates** (#73): Velopack updates the Tray and the Web together, from the GitHub releases, so both always have the
  same version and share one copy of .NET. Use `UpdateManager`; do not download and run the `.msi`: with Velopack
  1.2.161, a newer `.msi` over an older one can leave a ghost entry in the installed programs after a later uninstall
  (velopack#1004).
- **Install layout**:

  ```
  %LOCALAPPDATA%\Nameless.InfoPhoenix\current\   Tray and Web (replaced by the installer and by updates)
  %LOCALAPPDATA%\InfoPhoenix\
  ├─ data\      SQLite database, Lucene index, ui-preferences.json
  ├─ logs\      daily logs (Serilog): tray-*.log (Tray), web-*.log (Web)
  └─ backups\   database backups
  ```

- **The package id is never `InfoPhoenix`**: uninstalling deletes `%LOCALAPPDATA%\<package id>`, and that folder has
  the data and the backups.
- **The `.msi` is only made by `build/pack.ps1`**: the one that `vpk` 1.2.161 writes deletes, on uninstall and on
  upgrade, `%LOCALAPPDATA%\<title>` (the data folder) and `<drive>:\InfoPhoenix`. The script corrects both, and deletes
  the `.msi` if it cannot. Check this when Velopack is updated.

## Open decisions

- None at the moment.
