# #71 – Release workflow: publish an installer from a tag – plan

Ticket: [#71](https://github.com/marcoaoteixeira/InfoPhoenix/issues/71) ·
Stack: .NET 11 and GitHub Actions · Split: **BACKEND-ONLY** · UX spec: not needed · ADR: none (decisions go in `CLAUDE.md`).

## Goal

Pushing the tag `v1.2.3` builds, tests, packs and publishes a GitHub release with `Nameless.InfoPhoenix-win.msi` 1.2.3 and the files that
#73 needs for updates.

"Verified" means tried on this machine, in a throwaway clone with the code below, or read in the generated `.msi`. "Source" means read in the
code of Velopack 1.2.161 or of the GitHub CLI. Nothing was installed, and no workflow ran.

## Three problems found

**1. The `.msi` of Velopack 1.2.161 can delete the data.** On uninstall it deletes `%LOCALAPPDATA%\<RustAppId>`, and it writes the *title* there
instead of the package id (source). With the title `InfoPhoenix`, the generated `.msi` has `RustAppId = InfoPhoenix` (verified): the folder with the
database and the backups. An upgrade first removes the previous version, so it runs the same action. Velopack has already changed this for a later
version, but 1.2.161 is the latest stable one.
`pack.ps1` corrects the value in the `.msi` and reads it back. If the value is wrong, or if `vpk pack` fails, it deletes the `.msi` and fails
(verified): `vpk` moves its files one by one, so it can fail after the uncorrected `.msi` is already in `artifacts/releases`.
**Never install an `.msi` with the title `InfoPhoenix` that was not made by `pack.ps1`.**

**2. The same `.msi` deletes `<drive>:\InfoPhoenix`.** The cleanup action also deletes `[INSTALLFOLDER]`, which the `.msi` only sets when it
installs (`NOT Installed AND ...`). On uninstall the folder resolves to `{ROOTDRIVE}\InfoPhoenix`: whatever the user has there would be deleted
(source, and costing of the `.msi` on this machine: `C:\InfoPhoenix\`). `pack.ps1` changes the condition to
`NOT VELOPACK_INSTALLDIR AND (Installed OR UILevel<5)`, so the uninstall gets `%LOCALAPPDATA%\Nameless.InfoPhoenix` (verified by costing,
not by an uninstall). Found during the implementation.

**3. The Tray does not close when Windows asks.** An `.msi` closes running programs with the Restart Manager of Windows. With a small WinForms
program that has only a tray icon, as ours, it waited 30 seconds and failed; with the "force" option it waited 30 seconds and killed the program.
With a handler for `SystemEvents.SessionEnding`, the program closed cleanly in 0.2 seconds, and its child process too (verified).

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Trigger | Every tag (`tags: ['**']`), and a step that checks it. A wrong tag fails, as AC2 asks. | `tags: ['v*.*.*']`: a wrong tag does nothing, without a message. |
| Tag check | `^v(0\|[1-9][0-9]*)(\.(0\|[1-9][0-9]*)){2}$`, case-sensitive, then `git merge-base --is-ancestor HEAD origin/main` (both verified). It needs `fetch-depth: 0`. | – |
| Version | `-p:Version=1.2.3` in both `dotnet publish`, and `--packVersion`. `AssemblyVersion` is removed from `Directory.Build.props`, so it follows `Version`. Files, assemblies and `AppInfo.Version` get 1.2.3 (verified). Without the property, a build still has 1.0.0. | Write the version in a file: one more commit for each release. |
| Jobs | `pack` (Windows, `contents: read`) and `release` (`needs: pack`, `contents: write`). The files cross in one artifact. If anything in `pack` fails, `release` does not run. | One job: the build and the tests would run with a token that can write. |
| Creating the release | `gh release create ... --verify-tag --generate-notes`. With files, it creates a draft, uploads, and then publishes; if an upload fails, it deletes the draft (source). The notes list the pull requests since the previous release; for the first one, all of them (verified with the API that only returns the text). | `vpk upload github`: uploads the `Setup.exe` too, and does not write these notes. |
| Files | The `.msi`, the full and delta `.nupkg` of this version, and `releases.win.json`, which `UpdateManager` reads. | `RELEASES` (only for Squirrel, the predecessor of Velopack) and `assets.win.json` (only for `vpk upload`). |
| No `Setup.exe` | `vpk` always creates it with `--msi`; `--noInst` would skip both (source). It is not uploaded. `--noPortable` skips the zip. | – |
| Delta | `vpk download github` before the packing. Without a release it only warns, with exit code 0 (verified). From 0.1.0 to 0.2.0 the delta had 215 KB, and the full package 81 MB (verified). | – |
| Lower or repeated version | `vpk pack` fails when the previous release has the same or a higher version (verified). | – |
| Packing script | `build/pack.ps1`, used by the workflow and by hand. #81 removed scripts that only wrapped three `dotnet` commands; this one merges the folders, corrects the `.msi`, and must be tried locally before a tag. | Steps in the workflow: they could only be tried with a tag, or from a copy that would become different. |
| PowerShell | The script works in Windows PowerShell 5.1, the only one on the developer machine, and the workflow uses the same (`shell: powershell`). | – |
| Merging | Publish to two folders, then copy the Tray over the Web. Six files differ: the five of the ticket and `SQLitePCLRaw.provider.e_sqlite3.dll`. Today all have the same file version (verified). | Publish both to the same folder: MSBuild skips files by date. |
| Older file | Five lines in the script: fail if a file of the Tray has a lower version than the one it replaces. | – |
| `vpk` | Local tool in `.config/dotnet-tools.json`. A test compares it with `Directory.Packages.props`; `vpk` itself only logs a warning (source). `.config` goes in the file filter of `ci.yml`. | Only a comment. |
| End of the installation | `--instConclusion`, with a text in pt-BR. It keeps the accents (verified). The page also has the box "Iniciar o InfoPhoenix", ticked. | A message box in the Tray. |
| Language of the installer | Velopack uses the language of Windows, and has pt-BR (source). Only our text is always in pt-BR. | – |
| Shortcuts | The default: Desktop and Start menu. The script also corrects their description, which would be the text `[MsiDesktopShortcutDescription]`. | – |
| `.pdb` files | Left out, the default of `vpk`. | – |
| `appsettings.Development.json` | Stays in the package: it is only read in Development. | – |

`launchSettings.json` does not change: it sets `INFOPHOENIX_WEB_PATH`, so only the default of `ResolveWebPath` does.

## Code

`build/pack.ps1`, ASCII only (verified):

```powershell
# Publishes the Tray and the Web and packs them into the installer: ./build/pack.ps1 -Version 1.2.3
# Everything goes to artifacts/. The files for the release are in artifacts/releases.
param([Parameter(Mandatory)] [string] $Version)

$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."

# Windows PowerShell does not stop when a program fails.
function Assert-Success { if ($LASTEXITCODE -ne 0) { throw "The last command failed with exit code $LASTEXITCODE." } }

Remove-Item artifacts/app, artifacts/tray -Recurse -Force -ErrorAction Ignore

dotnet tool restore
Assert-Success
dotnet publish src/Nameless.InfoPhoenix.Web -c Release "-p:Version=$Version" -o artifacts/app
Assert-Success
dotnet publish src/Nameless.InfoPhoenix.Tray -c Release -r win-x64 --self-contained "-p:Version=$Version" -o artifacts/tray
Assert-Success

# One folder and one copy of .NET. The Tray wins: its System.Drawing.dll and others are the complete ones.
foreach ($file in Get-ChildItem artifacts/tray -File) {
    $other = Get-Item "artifacts/app/$($file.Name)" -ErrorAction Ignore
    if ($other -and $file.VersionInfo.FileVersionRaw -lt $other.VersionInfo.FileVersionRaw) {
        throw "$($file.Name) of the Tray is older than the one of the Web."
    }
}
Copy-Item artifacts/tray/* artifacts/app -Recurse -Force

# Velopack 1.2.161 writes the title in "RustAppId", and the .msi deletes %LOCALAPPDATA%\<RustAppId> on uninstall and on
# upgrade: that is the data folder. It also deletes [INSTALLFOLDER], which is only set on installation: on uninstall it
# would be <drive>:\InfoPhoenix, whatever is in it. The shortcuts would show "[MsiDesktopShortcutDescription]" as their
# description.
# The packing is inside the "try": vpk can fail after it has written the .msi, which then has none of these corrections.
$msi = "$PWD\artifacts\releases\Nameless.InfoPhoenix-win.msi"
try {
    # --packId is the folder in %LOCALAPPDATA% that is deleted on uninstall: never "InfoPhoenix", where the data is.
    dotnet vpk pack --packId Nameless.InfoPhoenix --packTitle InfoPhoenix --packAuthors 'Marco Teixeira' `
        --packVersion $Version --packDir artifacts/app --mainExe Nameless.InfoPhoenix.Tray.exe --runtime win-x64 `
        --icon resources/icons/application.ico --noPortable `
        --msi --instLocation PerUser --instConclusion resources/installer/conclusion.txt `
        --outputDir artifacts/releases
    Assert-Success

    $installer = New-Object -ComObject WindowsInstaller.Installer
    $database = $installer.OpenDatabase($msi, 1)
    $database.OpenView("UPDATE ``Property`` SET ``Value`` = 'Nameless.InfoPhoenix' WHERE ``Property`` = 'RustAppId'").Execute()
    $database.OpenView("UPDATE ``Shortcut`` SET ``Description`` = 'InfoPhoenix'").Execute()
    $database.OpenView("UPDATE ``InstallExecuteSequence`` SET ``Condition`` = 'NOT VELOPACK_INSTALLDIR AND (Installed OR UILevel<5)' WHERE ``Action`` = 'SetQuietDefaultInstallFolder'").Execute()
    $database.Commit()

    $view = $database.OpenView("SELECT ``Value`` FROM ``Property`` WHERE ``Property`` = 'RustAppId' AND ``Value`` = 'Nameless.InfoPhoenix'")
    $view.Execute()
    if (-not $view.Fetch()) { throw 'Uninstalling with this .msi would delete the data of the user.' }

    $view = $database.OpenView("SELECT ``Condition`` FROM ``InstallExecuteSequence`` WHERE ``Action`` = 'SetQuietDefaultInstallFolder'")
    $view.Execute()
    $row = $view.Fetch()
    if (-not $row -or $row.StringData(1) -notlike '*Installed OR*') { throw 'Uninstalling with this .msi could delete a folder of the user.' }
}
catch {
    # The database is still open: the file cannot be deleted before the COM objects are gone.
    $row = $view = $database = $installer = $null
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()
    if (Test-Path $msi) { Remove-Item $msi -Force }
    throw
}
```

`.github/workflows/release.yml` (passes `actionlint` 1.7.12):

```yaml
name: Release

on:
  push:
    tags: ['**'] # every tag, so that a wrong one fails instead of doing nothing

permissions:
  contents: read

jobs:
  pack:
    name: Build, test and pack
    runs-on: windows-latest
    timeout-minutes: 45
    steps:
      - name: Checkout
        uses: actions/checkout@v7
        with:
          fetch-depth: 0 # the history of main, to look for the commit of the tag
          persist-credentials: false

      - name: Check the tag
        id: tag
        run: |
          if ($env:GITHUB_REF_NAME -cnotmatch '^v(0|[1-9][0-9]*)(\.(0|[1-9][0-9]*)){2}$') {
            throw 'The tag is not v<major>.<minor>.<patch>.'
          }
          git merge-base --is-ancestor HEAD origin/main
          if ($LASTEXITCODE -ne 0) { throw 'The commit of the tag is not in main.' }
          "version=$($env:GITHUB_REF_NAME.Substring(1))" >> $env:GITHUB_OUTPUT

      - name: Setup .NET
        uses: actions/setup-dotnet@v6
        with:
          global-json-file: global.json

      - name: Restore
        run: dotnet restore InfoPhoenix.slnx

      - name: Build
        run: dotnet build InfoPhoenix.slnx -c Release --no-restore

      - name: Test
        run: dotnet test --solution InfoPhoenix.slnx -c Release --no-build

      - name: Restore tools
        run: dotnet tool restore

      # For the delta package. The first release has no previous one: the command only warns.
      - name: Download the previous release
        run: dotnet vpk download github --repoUrl "$env:GITHUB_SERVER_URL/$env:GITHUB_REPOSITORY" --outputDir artifacts/releases
        env:
          VPK_TOKEN: ${{ github.token }}

      - name: Pack
        shell: powershell # as on a developer machine
        run: ./build/pack.ps1 -Version ${{ steps.tag.outputs.version }}

      - name: Upload the files of the release
        uses: actions/upload-artifact@v7
        with:
          name: release
          # No Setup.exe, and no package of the previous release.
          path: |
            artifacts/releases/*.msi
            artifacts/releases/*-${{ steps.tag.outputs.version }}-*.nupkg
            artifacts/releases/releases.win.json

  # Runs only when everything above worked, and it is the only job that can write.
  release:
    name: Create the release
    needs: pack
    runs-on: ubuntu-latest
    timeout-minutes: 15
    permissions:
      contents: write
    steps:
      - name: Download the files of the release
        uses: actions/download-artifact@v8
        with:
          name: release

      # The release stays a draft until every file is uploaded.
      - name: Create the release
        run: >
          gh release create "$GITHUB_REF_NAME" *.msi *.nupkg releases.win.json
          --repo "$GITHUB_REPOSITORY" --verify-tag --generate-notes
        env:
          GH_TOKEN: ${{ github.token }}
```

`resources/installer/conclusion.txt`, UTF-8 (about 80 × 220 units on the page, enough for this text):

```
O InfoPhoenix foi instalado.

Ele fica na área de notificação do Windows, perto do relógio. Clique duas vezes no ícone para abrir.
```

`TrayApplicationContext` (compiles):

```csharp
// constructor, last line; and "-=" at the start of Dispose, because the event is static
SystemEvents.SessionEnding += OnSessionEnding;

// Also raised when the installer asks the Tray to close: without it, Windows waits 30 seconds for the Tray.
private void OnSessionEnding(object sender, SessionEndingEventArgs e) {
    // Not when already closing, with the icon hidden: a second Close() could kill the Web during its clean exit.
    if (_notifyIcon.Visible) {
        Close();
    }
}
```

It is also raised when the user signs out of Windows: the Web is then asked to stop, instead of being killed.

## Developer tasks (build order)

1. **Velopack in the Tray**: `Velopack` 1.2.161 in `Directory.Packages.props` and in the Tray, and `VelopackApp.Build().Run()` first in `Main`. (AC5)
2. **One folder**: `ResolveWebPath` without `web`; its test becomes `..._ThenUsesTheWebNextToTheTray`. In the Tray `.csproj`,
   `<SatelliteResourceLanguages>pt-BR</SatelliteResourceLanguages>`. (AC6)
3. **Close when Windows asks**: `OnSessionEnding`, above. (AC7)
4. **Version**: remove `AssemblyVersion` from `Directory.Build.props`. (AC1)
5. **Tool**: `vpk` 1.2.161 in `.config/dotnet-tools.json`, with a test in the Tray tests that compares it with `Directory.Packages.props`;
   `.config` in the file list of `ci.yml`. (AC10)
6. **Packing**: `resources/installer/conclusion.txt` and `build/pack.ps1`. (AC1, AC4, AC5, AC7)
7. **Workflow**: `release.yml`. (AC1–AC4, AC8, AC9)
8. **`CLAUDE.md`** (AC11):
   - "Applying updates – Web only", "Update safety" and "Updates" become one decision: Velopack updates the Tray and the Web together, from the
     GitHub releases (#73); both always have the same version, and share one copy of .NET.
   - "Install layout": applications in `%LOCALAPPDATA%\Nameless.InfoPhoenix\current\`; `data\`, `logs\` and `backups\` stay in
     `%LOCALAPPDATA%\InfoPhoenix\`. The package id is never `InfoPhoenix`, and the `.msi` is only made by `build/pack.ps1`, with the reason.
   - New decision: releases come from a tag `v<major>.<minor>.<patch>` in `main`; only the `.msi` is offered.
   - "Stack": the Tray is self-contained too. "Physical structure": `build/` and `release.yml`. "Commands": `./build/pack.ps1 -Version 1.2.3`.
   - In `WebProcess.cs` and `ControlApi.cs`, the comments say that an older Tray may drive a newer Web. That is no longer true: correct them.

## Checks

On this machine, without installing:

| # | AC | Check | Expected |
|---|---|---|---|
| 1 | AC6, AC10 | Build and tests, as in `ci.yml`. | Pass. A different `vpk` version makes the test fail. |
| 2 | AC1, AC4 | With no `artifacts/releases`: `./build/pack.ps1 -Version 0.1.0`, then `0.2.0`. | `.msi`, full and delta. `Nameless.InfoPhoenix.Web.exe` and the Tray have the version. |
| 3 | AC7 | The property `RustAppId` in the `.msi`. Change the `UPDATE` in the script to another value, delete `artifacts/releases` (else `vpk` fails first, on the repeated version) and run it again. The same with the condition of `SetQuietDefaultInstallFolder`. | `Nameless.InfoPhoenix`. The script fails with "Uninstalling with this .msi would delete the data of the user." and leaves no `.msi`. |
| 4 | AC3 | `./build/pack.ps1 -Version 0.1.0` after 0.2.0 (in a console, `vpk` asks; answer no). | Fails, and leaves no `.msi`: the one of 0.2.0 is removed too, and can be made again. |
| 5 | AC2 | The script of "Check the tag" with `v1.2.3`, `1.2.3`, `V1.2.3`, `v1.2`, `v01.2.3`, `v1.2.3-beta`, and with a commit outside `main`. | Only the first passes. |
| 6 | AC9 | `actionlint`. | No errors. |

The design already did 2, 4, 5 and 6, and the first half of 3, with these results. The packing takes about one minute.

After the merge, by the owner, with the tags `v0.1.0` and `v0.1.1` and a VM without .NET and without administrator rights:

| # | AC | Check | Expected |
|---|---|---|---|
| 7 | AC1, AC3, AC4, AC8, AC9 | The run of the workflow, and the page of the release. | One release with the `.msi`, one `.nupkg` and `releases.win.json`; the notes list the pull requests. |
| 8 | AC5, AC6 | Install the `.msi`, finish with the box ticked, open from the Start menu, then from the tray icon. | The last page shows our text. The pages have styles and working buttons. "Configurações" shows 0.1.0. |
| 9 | AC7 | Create a collection. **Copy `%LOCALAPPDATA%\InfoPhoenix` to another folder.** With the Web open, uninstall in the Windows settings. | Windows offers to close InfoPhoenix and does it in about half a minute. The applications are gone; `data`, `logs` and `backups` are still there. |
| 10 | AC7 | Install again. | The same collection. |
| 11 | AC4 | In the same VM session, with a second tag such as `v0.1.1`: install it over `v0.1.0`, with InfoPhoenix open. | One entry in the installed programs, the same collections, and the release has a delta. |
| 12 | AC2 | Optional: a tag `teste`; delete it after. | The run fails and there is no release. |

Measured with a silent test `.msi` of another identity, corrected by the same script: the installation took 5 s, an upgrade over a running
InfoPhoenix 41 s, and an uninstall with it running 33 s. About 26 s of these two is the Restart Manager looking for the files in use; the
applications close in about 2 s. All test files in `%LOCALAPPDATA%\<title>\` and `<drive>:\<title>\` survived both, and nothing was left behind
(folder, shortcuts, uninstall entry, processes).

## Risks and accepted behaviour

- **Not known until check 9**: what the uninstall shows with windows while InfoPhoenix is open. Only silent runs were measured.
- Accepted: Windows asks the Tray and the Web to close at the same time, so the Tray may log "Could not ask the Web to stop; it was killed."
  although the Web closed by itself.
- Accepted: if another program cancels a Windows sign-out, the Tray is already closed and must be opened again.
- With Velopack 1.2.161, installing a newer `.msi` over an older one can leave a ghost entry in the installed programs after a later uninstall
  (velopack#1004). velopack#1012 corrects it, but only in the pre-release 1.3.39. Check 11 looks for it.
- Unsigned: Windows warns when the `.msi` is opened.
- Do not install the `.msi` over an installation made with a `Setup.exe` of the exploration: both use the same folder and have separate entries to
  uninstall. Uninstall that one first. No release ever has a `Setup.exe`.
- Do not use a version twice: two `.msi` with the same version are installed side by side. For a bad release, publish the next patch version.
- If the job `release` fails, "Re-run failed jobs" creates the release from the same files.
- Installing an older `.msi` over a newer one is refused, with a message in English.
- When Velopack is updated, check if `RustAppId` and `INSTALLFOLDER` are right by themselves, and remove the corrections. With code signing, the correction must come before the signature.
- For #73: update with `UpdateManager`, which does not run the `.msi` (so no velopack#1004); do not download and run the `.msi`.
- For #73: an installation from the `.msi` has no local full package, so its first update downloads the full one (81 MB). Deltas work after that (source).

No ADR: this project keeps its decisions in `CLAUDE.md`.
