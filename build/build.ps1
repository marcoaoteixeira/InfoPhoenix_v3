# Restores, builds in Release and runs all tests. The GitHub workflows run this same script.
# The test results (.trx) go to TestResults/ at the repository root.

$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$solution = Join-Path $root 'InfoPhoenix_v3.slnx'
$results = Join-Path $root 'TestResults'

function Invoke-Step([string] $Name, [scriptblock] $Command) {
    Write-Host "== $Name"
    & $Command
    if ($LASTEXITCODE -ne 0) {
        Write-Host "== $Name failed (exit code $LASTEXITCODE)" -ForegroundColor Red
        exit $LASTEXITCODE
    }
}

if (Test-Path $results) {
    Remove-Item $results -Recurse -Force
}

# dotnet reads global.json from the current folder.
Push-Location $root
try {
    Invoke-Step 'Restore' { dotnet restore $solution }
    Invoke-Step 'Build' { dotnet build $solution --configuration Release --no-restore }
    Invoke-Step 'Test' {
        dotnet test --solution $solution --configuration Release --no-build --results-directory $results --report-xunit-trx
    }
} finally {
    Pop-Location
}
