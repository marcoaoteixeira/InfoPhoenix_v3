# Runs build.ps1 on a clean checkout of the last commit, in a temporary folder. Run it before a push:
# a build that works here can fail on GitHub, for example when a file was not committed.

$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$checkout = Join-Path ([IO.Path]::GetTempPath()) "infophoenix-check-$([guid]::NewGuid().ToString('N').Substring(0, 8))"

$changes = @(git -C $root status --porcelain)
$warning = "== Warning: $($changes.Count) uncommitted changes were not checked"
if ($changes.Count -gt 0) {
    Write-Host $warning -ForegroundColor Yellow
    $changes | ForEach-Object { Write-Host "   $_" }
}

$tests = @()
try {
    # --shared copies no objects, and nothing is written in this repository.
    git clone --quiet --shared $root $checkout
    $exitCode = $LASTEXITCODE
    if ($exitCode -eq 0) {
        & (Join-Path $checkout 'build\build.ps1')   # its "exit" ends only build.ps1
        $exitCode = $LASTEXITCODE

        # The results come from the .trx files: dotnet writes the console in the language of Windows.
        foreach ($file in Get-ChildItem (Join-Path $checkout 'TestResults') -Filter *.trx -ErrorAction SilentlyContinue) {
            $trx = New-Object System.Xml.XmlDocument
            $trx.Load($file.FullName)
            $tests += @($trx.TestRun.Results.UnitTestResult)
        }
    }
} finally {
    if (Test-Path $checkout) {
        # -Force: git files are read-only.
        Remove-Item $checkout -Recurse -Force
    }
}

if ($tests.Count -gt 0) {
    $passed = @($tests | Where-Object { $_.outcome -eq 'Passed' })
    $failed = @($tests | Where-Object { $_.outcome -eq 'Failed' })
    $skipped = @($tests | Where-Object { $_.outcome -eq 'NotExecuted' })
    Write-Host "== Tests: $($passed.Count) passed, $($failed.Count) failed, $($skipped.Count) skipped"
    $failed | ForEach-Object { Write-Host "   Failed: $($_.testName)" }
    $skipped | ForEach-Object { Write-Host "   Skipped: $($_.testName)" }
}

if ($changes.Count -gt 0) {
    Write-Host $warning -ForegroundColor Yellow
}

if ($exitCode -ne 0) {
    Write-Host "== Check failed (exit code $exitCode)" -ForegroundColor Red
} else {
    Write-Host '== Check passed' -ForegroundColor Green
}
exit $exitCode
