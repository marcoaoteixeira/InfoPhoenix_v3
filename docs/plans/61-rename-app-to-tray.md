# #61 – Rename the App project to Tray – plan

Ticket: [#61](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/61) ·
Stack: .NET 11 (WinForms tray, ASP.NET Core Web) · Split: **BACKEND-ONLY** · UX spec: not needed · ADR: none.

## Goal

`Nameless.InfoPhoenix.App` becomes `Nameless.InfoPhoenix.Tray`: folders, projects, assemblies, namespaces, log prefix, comments and `CLAUDE.md`.
Besides the names, nothing changes in behavior.

"Verified" means tried in a throwaway clone with the replacements below: each commit builds without warnings, and all 445 tests
pass after commits 1 and 3. The tray itself was not started.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Commits | Three: names, log prefix, comments and docs. Moving and renaming go in the same commit. Git still sees every file as renamed, with at least 77% similarity (the limit is 50%), and `git log --follow` reaches the old commits (verified). | A commit with only `git mv`: not needed, and it would not build without edits anyway. |
| `using Nameless.InfoPhoenix.App.Tray;` | Delete the line in both files that have it. The replacement would give `Tray.Tray`, which does not exist. | – |
| Namespace collisions | None (verified): there is no type called `Tray`. | – |
| `RootNamespace` | Changes together with the namespace of `Program`: WinForms generates `ApplicationConfiguration` in it. | – |
| Resource key of the menu | `Tray_ViewLogsWin` / `TrayViewLogsWin` becomes `Tray_ViewLogsTray` / `TrayViewLogsTray`, value `Tray`. The first `Tray` is the screen, the second the log, as in `Tray_ViewLogsWeb`. | – |
| Other resource keys | Stay, also `App_AlreadyRunning`: it is about InfoPhoenix as a whole. | – |
| Log messages | `InfoPhoenix Tray {Version} started.` and `The Tray crashed.` | – |
| Old `win-*.log` files | Deleted by hand. | Code to rename or remove them: not worth it for one user. |

## Developer tasks (build order)

`S` = `src/Nameless.InfoPhoenix.Tray`, `T` = `tests/Nameless.InfoPhoenix.Tray.Tests`, `W` = `src/Nameless.InfoPhoenix.Web`.

### 1. `refactor(#61): rename the App project to Tray` (AC1–AC4, AC7, AC8)

Move:

```bash
git mv src/Nameless.InfoPhoenix.App src/Nameless.InfoPhoenix.Tray
git mv src/Nameless.InfoPhoenix.Tray/Nameless.InfoPhoenix.App.csproj src/Nameless.InfoPhoenix.Tray/Nameless.InfoPhoenix.Tray.csproj
git mv src/Nameless.InfoPhoenix.Tray/Tray/TrayApplicationContext.cs src/Nameless.InfoPhoenix.Tray/TrayApplicationContext.cs
git mv tests/Nameless.InfoPhoenix.App.Tests tests/Nameless.InfoPhoenix.Tray.Tests
git mv tests/Nameless.InfoPhoenix.Tray.Tests/Nameless.InfoPhoenix.App.Tests.csproj tests/Nameless.InfoPhoenix.Tray.Tests/Nameless.InfoPhoenix.Tray.Tests.csproj
```

Then, in this order:

1. Delete the line `using Nameless.InfoPhoenix.App.Tray;` in `S/Program.cs` and `T/TrayApplicationContextTests.cs`.
2. `S/TrayApplicationContext.cs`: `namespace Nameless.InfoPhoenix.App.Tray;` becomes `namespace Nameless.InfoPhoenix.Tray;`.
3. Replace `Nameless.InfoPhoenix.App` with `Nameless.InfoPhoenix.Tray` everywhere in these files:

| File | Occurrences | What |
|---|---|---|
| `InfoPhoenix_v3.slnx` | 4 | Both project paths |
| `S/Nameless.InfoPhoenix.Tray.csproj` | 3 | `RootNamespace`, `LogicalName` of the icon, `InternalsVisibleTo` |
| `S/Program.cs` | 4 | Two `using`, namespace, mutex |
| `S/TrayApplicationContext.cs` | 4 | Three `using`, `IconResourceName` |
| `S/Properties/launchSettings.json` | 1 | Profile name |
| `S/Logging/LogFiles.cs`, `S/Resources/Strings.cs`, `S/Web/WebProcess.cs` | 1 each | Namespace |
| `T/Nameless.InfoPhoenix.Tray.Tests.csproj` | 2 | `ProjectReference` |
| `T/TrayApplicationContextTests.cs` | 3 | Two `using`, namespace |
| `T/Web/RealWebProcessTests.cs` | 2 | `using`, namespace |
| `T/ProgramTests.cs`, `T/Logging/LogFilesTests.cs`, `T/Web/FakeWeb.cs`, `T/Web/HttpStub.cs`, `T/Web/StandardHandlesTests.cs`, `T/Web/WebProcessTests.cs` | 1 each | Namespace |

### 2. `refactor(#61): use the tray- prefix for the logs of the Tray` (AC5, AC6)

| File | Replace |
|---|---|
| `S/Logging/LogFiles.cs` | `win-` with `tray-` (2: the comment and the path) |
| `S/TrayApplicationContext.cs` | `Strings.TrayViewLogsWin` with `Strings.TrayViewLogsTray`; `"win-"` with `"tray-"` |
| `S/Resources/Strings.cs` | `ViewLogsWin` with `ViewLogsTray` (2) |
| `S/Resources/Strings.resx` | The key with `Tray_ViewLogsTray` and its value `Win` with `Tray` |
| `S/Program.cs` | `InfoPhoenix App {Version} started.` and `The App crashed.` with `Tray` |
| `T/Logging/LogFilesTests.cs` | `win-` with `tray-` (4) |
| `T/TrayApplicationContextTests.cs` | `"win-"` with `"tray-"`; `"Win"` with `"Tray"` (2: the assert and a comment); `AppLog` with `TrayLog` (6: two test names and `ReadAppLog`) |

### 3. `docs(#61): call the App Tray in the comments and CLAUDE.md` (AC2)

Comments only:

| File | Replace |
|---|---|
| `S/Logging/LogFiles.cs` | `the App` with `the Tray` (2) |
| `S/Program.cs` | `the App` with `the Tray` (2) |
| `S/TrayApplicationContext.cs` | `the App` with `the Tray` (1) |
| `S/Web/WebProcess.cs` | `older App`, `The App`, `the App` (2): `App` with `Tray`; `the tray calls` with `the Tray calls` |
| `W/Documents/OriginalFile.cs`, `W/Infrastructure/AppPaths.cs` | `the tray App` with `the Tray` (1 each) |
| `W/Program.cs` | `The tray App` and `the tray App` with `The Tray` and `the Tray`. **Not** `MapRazorComponents<App>`. |
| `W/Infrastructure/ControlApi.cs` | `the tray App` with `the Tray`; `an older App` with `an older Tray`; `the App passes` with `the Tray passes` |
| `W/Nameless.InfoPhoenix.Web.csproj` | `The App starts` with `The Tray starts` |
| `tests/Nameless.InfoPhoenix.Web.Tests/Infrastructure/ControlApiTests.cs` | `the App tests` with `the Tray tests` |

`CLAUDE.md`: replace the whole word `App` with `Tray` everywhere (21; every one is about this project). Then, by hand:

- The title `### Tray – tray context menu` becomes `### Tray – context menu`.
- In the install layout, `win-*.log` becomes `tray-*.log`. `win-x64` and `WinExe` stay.
- Remove one space before `# build the solution first` and before `Tray (root, updated manually)`, to keep the columns aligned.

`README.md`, `.github/`, `Directory.*.props` and `docs/epics/` have nothing to change (verified).

## Checks

| AC | Check | Expected |
|---|---|---|
| AC1 | `dotnet build InfoPhoenix_v3.slnx` after each commit; `dotnet test --solution InfoPhoenix_v3.slnx` at the end. | No warnings; all tests pass. They cover the icon name too. |
| AC2 | `git grep -nF "Nameless.InfoPhoenix.App" -- ":!docs/plans" ":!poc"` and `git ls-files \| grep -F "Nameless.InfoPhoenix.App" \| grep -vE "^(docs/plans\|poc)/"` | Nothing. The new names cannot match. |
| AC2 | `git grep -nE "\bApp\b\|AppLog\|\bwin-\|ViewLogsWin\|\"Win\"" -- ":!docs/plans" ":!poc" ":!resources"` | Only `MapRazorComponents<App>` and `win-x64`. |
| AC3 | `git grep -nF "InfoPhoenix.Tray.Tray" -- ":!docs/plans"` and `git ls-files "src/Nameless.InfoPhoenix.Tray/Tray/"` | Nothing. The first may only match `Nameless.InfoPhoenix.Tray.TrayApplicationContext`, and nothing writes that today. |
| AC4 | By hand: close the old App, build the solution, `dotnet run --project src/Nameless.InfoPhoenix.Tray`; double-click the icon; "Fechar". | The icon shows, the browser opens the Web, both processes end. |
| AC5 | In the same run, `%LOCALAPPDATA%\InfoPhoenix\logs\`. | `tray-<yyyyMMdd>.log` has `InfoPhoenix Tray ... started.` |
| AC6 | Tests for the texts and the search of the file; by hand, click both items. | "Web" opens the latest `web-*.log`, "Tray" the latest `tray-*.log`. |
| AC7 | By hand: a second `dotnet run` while the first is open. | "O InfoPhoenix já está em execução...". |
| AC8 | `git diff -M --name-status origin/main...HEAD` and `git log --follow --oneline -- src/Nameless.InfoPhoenix.Tray/TrayApplicationContext.cs` | 17 lines with `R`, none with `D`; `A` only for this plan. The log shows the commits before the rename. |

## By hand, after the merge (user)

1. Close the old App **before** starting the new Tray: the mutex has another name, so both would run, each with its own Web on the same data.
2. Pull `main` and delete `src/Nameless.InfoPhoenix.App` and `tests/Nameless.InfoPhoenix.App.Tests`: Git leaves their `bin/` and `obj/` there.
3. In Visual Studio, choose `Nameless.InfoPhoenix.Tray` as the startup project again.
4. Optional: delete `%LOCALAPPDATA%\InfoPhoenix\logs\win-*.log`.

## Risks

- The icon name is in the project file and in `IconResourceName`. If only one changes, it builds but fails at startup. The tests catch it.
- #78 (Web search) is open at the same time. Here the Web changes only in comments, so a conflict is unlikely and easy to solve.

No ADR needed: only names change, the structure of the solution stays the same.
