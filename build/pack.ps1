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
