# #69 – Check the build locally before a push – plan

> History: #81 removed `build/build.ps1` and `build/check.ps1`. The pull request check (`ci.yml`) replaces them.

Ticket: [#69](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/69) ·
Stack: PowerShell script around the .NET 11 build · Split: **BACKEND-ONLY** · UX spec: not needed · ADR: none.

## Goal

`./build/check.ps1` runs `build/build.ps1` on a clean checkout of the last commit, and says "passed" or "failed".

`build/build.ps1` came with #70 and **does not change**: it already restores, builds in Release, runs all tests, names the step that failed
and returns its exit code. It works from any folder, because it finds the repository from its own location.

"Verified" means tried with a prototype of the script on this machine, in Windows PowerShell 5.1.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Clean checkout | `git clone --quiet --shared <root> <folder>`. It has the last commit of the folder where the script is, also in a worktree (verified). It writes nothing in the repository, and deleting the folder removes everything. `--shared` copies no objects. | `git worktree add --detach`: it registers the folder in `.git`, which the other worktrees share. An interrupted run leaves an entry to prune. |
| Folder | `infophoenix-check-<8 random characters>` in the user's temporary folder. The random part lets two worktrees be checked at the same time. | A fixed name: two runs would delete each other's files. |
| Removal | `Remove-Item -Recurse -Force` in a `finally`. `-Force` is needed for the read-only files of git. | Retries, or stopping the build servers: no file was locked after the tests (verified). |
| Which tests failed, and how many were skipped | Read from the `.trx` files, before the folder is removed. | The console output: `dotnet` writes it in the language of Windows. |
| Uncommitted changes | `git status --porcelain` before the clone, which includes new files. The warning comes at the start, with the list, and again next to the result, because the build output pushes the first one off the screen. It does not change the exit code. | Stopping: the ticket asks for a warning. |
| Exit code | The one of `build.ps1`, or the one of `git clone` if it fails. | – |

## Script

```powershell
$checkout = Join-Path ([IO.Path]::GetTempPath()) "infophoenix-check-$([guid]::NewGuid().ToString('N').Substring(0, 8))"

try {
    git clone --quiet --shared $root $checkout
    $exitCode = $LASTEXITCODE
    if ($exitCode -eq 0) {
        & (Join-Path $checkout 'build\build.ps1')   # its "exit" ends only build.ps1
        $exitCode = $LASTEXITCODE
        # read TestResults\*.trx, when there are any
    }
} finally {
    # remove $checkout, if it exists
}
```

Rules for the developer:

- It must run in Windows PowerShell 5.1: no `&&`, no `??`, no ternary. ASCII only, because 5.1 misreads UTF-8 without a BOM.
- Do not redirect the error output of `git` or `dotnet`: with `$ErrorActionPreference = 'Stop'`, 5.1 turns it into an exception.
- Load each `.trx` with `XmlDocument.Load`, which respects its encoding. There is one file per test project. The tests are in
  `TestRun.Results.UnitTestResult`, with `testName` and `outcome`: `Passed`, `Failed` or `NotExecuted` (skipped).
- When the build fails there is no `.trx`, so there is no test summary.

The end of the output, after the folder is removed:

```
== Tests: 440 passed, 1 failed, 1 skipped
   Failed: Nameless.InfoPhoenix.Web.Tests.SomeTests.SomeTest
   Skipped: Nameless.InfoPhoenix.Web.Tests.OtherTests.OtherTest
== Warning: 2 uncommitted changes were not checked
== Check failed (exit code 2)
```

On success, the last line is `== Check passed`. The step that failed is in the line of `build.ps1`, for example `== Test failed (exit code 2)`,
and the error messages are above it.

## Developer tasks (build order)

1. **`build/check.ps1`**. (AC1–AC6)
2. **`CLAUDE.md`**, in "Commands": `./build/check.ps1`, with a comment that it checks the last commit, before a push. (AC7)
3. **Checks**, below.

## Checks

No automated test: the project has no PowerShell test framework, and one script does not justify it. Checks 2 to 4 need commits, so they run
in a throwaway clone outside the repository, with the new `check.ps1` committed in it.

| # | AC | Check | Expected |
|---|---|---|---|
| 1 | AC1, AC5, AC6 | Run in the worktree, with Word installed. | "Check passed", exit code 0, 0 skipped. `git status` and `git worktree list` are the same as before, and there is no `infophoenix-check-*` folder. |
| 2 | AC2, AC5, AC6 | Commit one test that fails and one that calls `Assert.Skip`. | The step `Test` and both names, 1 skipped, exit code other than 0, no folder left. |
| 3 | AC3, AC5 | `git rm --cached` a source file that is needed, commit, and keep it on the disk. | The step `Build` fails, exit code other than 0, no folder left. |
| 4 | AC4 | One changed file and one new file. | Both warnings, and the result does not change because of them. |
| 5 | AC5 | Ctrl+C during the build, and again during the tests. | No folder left. |

The prototype already did 1, 2, 3 and 5. A run took about 1 minute.

## Accepted behaviour

- The NuGet packages come from the user's cache, so a package that is no longer on nuget.org is not noticed.
- Closing the window or turning off the computer during a run can leave the folder in the temporary folder. It is safe to delete by hand.
- After Ctrl+C there is no "passed" or "failed" line, and the exit code means nothing.
- Differences in the GitHub machine, such as the language of Windows, can still make a build fail only there (ticket).

No ADR needed: a development script, with no new package and no change to the structure.
