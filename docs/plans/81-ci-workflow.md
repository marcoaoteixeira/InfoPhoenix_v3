# #81 – CI workflow without scripts, with coverage and a file filter – plan

Ticket: [#81](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/81) ·
Stack: GitHub Actions around the .NET 11 build · Split: **BACKEND-ONLY** · UX spec: not needed · ADR: none.

## Goal

`.github/workflows/ci.yml` runs `dotnet` directly, shows the coverage on the page of the run, and builds only when a relevant file changed.
`development.yml`, `build/build.ps1` and `build/check.ps1` are removed.

"Verified" means tried on this machine, in a throwaway clone. Nothing was run on GitHub.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Where the filter is | A first job, `changes`, and an `if` on `Build and test`. The job keeps its name, so the ruleset does not change. | `on.pull_request.paths`: the required check would stay pending. One job with an `if` on every step: the same condition nine times. |
| Finding the files | `git diff HEAD^1 HEAD` on the merge commit that GitHub checks out. `HEAD^1` is `main`, so commits that only `main` has are not listed (verified). It needs `fetch-depth: 2` and no permission besides `contents: read`. | `dorny/paths-filter`: a third-party action for one git command. `gh api .../files`: needs `pull-requests: read` and paging. |
| Moved and deleted files | `--no-renames` lists the old path too, so moving a file out of `src/` still builds (verified). Deleted files are listed (verified). | The default of git: a move shows only the new path. |
| The list | Paths of the ticket, without `/**`: git takes a folder as everything in it. They start at the root, so `poc/global.json` does not match `global.json` (verified). | – |
| `changes` fails | Build unless the answer is exactly `false`: `!cancelled() && needs.changes.outputs.build != 'false'`. A failed step writes no answer (verified), so the build runs. `!cancelled()` replaces the implicit `success()`, which would skip the job, and GitHub accepts a skipped job as passed. | `always()`: a new commit would no longer cancel the build of the previous one. |
| Coverage package | `Microsoft.Testing.Extensions.CodeCoverage` 18.12.0, the latest. It needs Microsoft.Testing.Platform 2.5.0 or later, and `xunit.v3` 4.0.4 brings 2.5.3 (verified). | – |
| Test command | `dotnet test --solution ... --coverage --coverage-output-format cobertura`, without the `--` of the Nameless workflow (verified). | – |
| Reports to read | `TestResults/*.cobertura.xml`: one file per test project. The SDK also writes `TestResults/merged/`, with the same data again. | `**/*.cobertura.xml`: reads everything twice. |
| Coverage report | `danielpalme/ReportGenerator-GitHub-Action@5.6.4`, the action of the Nameless workflow, in its latest version. It has no major tag such as `v5`. It gets no token. Its tool has a build for .NET 11 (verified). | The tool in `.config/dotnet-tools.json`: no third-party action, but not the steps the ticket asks for. |
| Report types | `HtmlInline` for the download and `MarkdownSummaryGithub` for the page. | Also `Cobertura`, as in Nameless: nothing reads it. |
| Test results | Only `TestResults/*.trx`, uploaded right after the tests, also on failure. | – |
| When a test fails | No coverage report: its steps are skipped. | `always()` on the upload, as in Nameless: there would be no report to upload. |
| `docs/plans/69-local-build-check.md` | Stays as it is: plans are history. | – |

## Workflow

This text passes `actionlint` 1.7.12 (verified).

```yaml
name: CI

on:
  pull_request:
    branches: [main]

permissions:
  contents: read

# A new commit cancels the run of the previous one.
concurrency:
  group: ${{ github.workflow }}-${{ github.ref }}
  cancel-in-progress: true

jobs:
  # The filter is not in "on.pull_request.paths": the required check "Build and test" would stay pending.
  changes:
    name: Find changed files
    runs-on: ubuntu-latest
    timeout-minutes: 5
    outputs:
      build: ${{ steps.files.outputs.build }}
    steps:
      - name: Checkout
        uses: actions/checkout@v7
        with:
          fetch-depth: 2 # the merge commit of the pull request and its parents
          persist-credentials: false

      # HEAD^1 is the last commit of main. --no-renames also lists the old path of a moved file.
      - name: Find changed files
        id: files
        run: |
          files=$(git diff --name-only --no-renames HEAD^1 HEAD -- \
            .github/workflows \
            resources/icons \
            resources/libs \
            resources/sample_docs \
            src \
            tests \
            InfoPhoenix_v3.slnx \
            Directory.Build.props \
            Directory.Packages.props \
            global.json \
            nuget.config \
            .editorconfig)
          echo "$files"
          if [ -n "$files" ]; then build=true; else build=false; fi
          echo "build=$build" >> "$GITHUB_OUTPUT"

  build:
    name: Build and test # required by the ruleset of main
    needs: changes
    # Skipped, which GitHub accepts as passed, only on "false". Without !cancelled(), a failure in "changes" would also skip it.
    if: ${{ !cancelled() && needs.changes.outputs.build != 'false' }}
    runs-on: windows-latest
    timeout-minutes: 30
    steps:
      - name: Checkout
        uses: actions/checkout@v7
        with:
          persist-credentials: false

      - name: Setup .NET
        uses: actions/setup-dotnet@v6
        with:
          global-json-file: global.json

      - name: Restore
        run: dotnet restore InfoPhoenix_v3.slnx

      - name: Build
        run: dotnet build InfoPhoenix_v3.slnx -c Release --no-restore

      - name: Test with coverage
        run: >
          dotnet test --solution InfoPhoenix_v3.slnx -c Release --no-build
          --results-directory TestResults --report-xunit-trx
          --coverage --coverage-output-format cobertura

      - name: Upload test results
        if: ${{ !cancelled() }}
        uses: actions/upload-artifact@v7
        with:
          name: test-results
          path: TestResults/*.trx

      # One file per test project. The subfolder "merged" has the same data again.
      - name: Generate coverage report
        uses: danielpalme/ReportGenerator-GitHub-Action@5.6.4
        with:
          reports: TestResults/*.cobertura.xml
          targetdir: coveragereport
          reporttypes: HtmlInline;MarkdownSummaryGithub

      - name: Publish coverage summary
        run: Get-Content coveragereport/SummaryGithub.md >> $env:GITHUB_STEP_SUMMARY

      - name: Upload coverage report artifact
        uses: actions/upload-artifact@v7
        with:
          name: coverage-report
          path: coveragereport
          retention-days: 14
```

A new root file that affects the build, such as `Directory.Build.targets`, must be added to the list by hand.

## Developer tasks (build order)

1. **Coverage package**: `PackageVersion` in the "Testing" group of `Directory.Packages.props`, and `PackageReference` in both test projects. (AC3)
2. **Workflow**: `git mv` `development.yml` to `ci.yml`, with the content above. (AC1–AC7)
3. **Remove** `build/build.ps1` and `build/check.ps1`. (AC8)
4. **`CLAUDE.md`** (AC8):
   - "Physical structure": remove the `build/` line; in the `.github/` line, `` `ci.yml`: build and test each PR that changes a relevant file ``.
   - "Commands": remove the two `./build/` lines.
   - The path `poc/src/InfoPhoenix.Poc/build/SingleFileStaticAssets.targets` stays: it is another folder.
5. **Local checks**, below.

The text of #71 (AC9) is changed on GitHub, not in this branch.

## Checks

On this machine:

| # | AC | Check | Expected |
|---|---|---|---|
| 1 | AC2, AC3 | The three `dotnet` commands of the workflow, in the worktree. | Exit code 0. In `TestResults/`: two `.trx` and two `.cobertura.xml`. |
| 2 | AC5–AC7 | The script of the step "Find changed files" with `bash -e`, in a throwaway clone: a change in `README.md`, `docs/` and `poc/`; a change in `src/`; a file moved from `src/` to `docs/`; a clone with `--depth 1`. | `false`; `true`; `true`; exit code 128 and no answer. |
| 3 | AC1 | `actionlint` on `ci.yml`. | No errors. |
| 4 | AC1, AC8 | `git grep -nE "build\.ps1\|check\.ps1\|development\.yml" -- ":!docs/plans"` | Nothing. |

Only on GitHub:

| # | AC | Check | Expected |
|---|---|---|---|
| 5 | AC1–AC5 | The pull request of this ticket: it changes listed files, and GitHub already uses its `ci.yml`. | The workflow `CI` builds, the summary is on the page of the run, `test-results` and `coverage-report` can be downloaded. |
| 6 | AC2, AC4, AC7 | In the same pull request, one temporary commit with `fetch-depth: 1` in `changes` and a test that fails. Remove it before the merge. | `Find changed files` fails, `Build and test` still runs and fails, `test-results` can be downloaded, the merge is blocked. |
| 7 | AC6 | After the merge, a pull request that changes only a document. It cannot be tried before: until then, every pull request to `main` with this workflow also changes it. | `Build and test` is skipped and the merge is allowed. |

The design already did 1 and 3, and 2 with the same results. The tests took 44 seconds with coverage and 42 without. With one failing test,
the exit code was 2 and the `.trx` files were there. The report has the App at 81% and the Web at 52% of the lines.

## Accepted behaviour

- Cancelling a run by hand while `changes` is running may leave `Build and test` as skipped, which GitHub accepts. Not verified. Run it again before the merge.
  A run cancelled by a new commit does not matter: the merge looks at the new commit.
- The Word tests are skipped on GitHub, so the coverage there is lower than on a machine with Word.
- The coverage of the Web process that the App tests start is included.
- The summary shows "Feature is only available for sponsors" for the method coverage.
- When the build fails there is no `.trx`, and the upload only gives a warning.

No ADR needed: a workflow and a test package, with no change to the structure of the application.
