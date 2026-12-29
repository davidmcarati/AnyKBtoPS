<#
.SYNOPSIS
    Builds AnyKBtoPS and installs it for the current user, with Desktop and Start menu shortcuts.

.DESCRIPTION
    Publishes the app into a fixed folder (default %LOCALAPPDATA%\Programs\AnyKBtoPS), so it no
    longer runs from the build output that every rebuild overwrites. Run it again after pulling
    changes to update the installed copy.

    - Profiles and settings in <Destination>\data are never touched by an update.
    - On the first install, profiles from the development build folder are copied over, if any.
    - Needs no administrator rights. Registers nothing at Windows startup, installs no driver.
      ViGEmBus must already be installed (see README).

.EXAMPLE
    .\scripts\Install-AnyKBtoPS.ps1 -Launch
#>
[CmdletBinding()]
param(
    [string]$Destination = (Join-Path $env:LOCALAPPDATA 'Programs\AnyKBtoPS'),

    # Where to take existing profiles from on the first install. Default: the build folder.
    [string]$ImportDataFrom,

    [switch]$NoShortcuts,

    [switch]$Launch
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
# Not a parameter default: Windows PowerShell 5.1 leaves $PSScriptRoot empty there with -File.
if (-not $ImportDataFrom) {
    $ImportDataFrom = Join-Path $repo 'src\InputBridge.App\bin\Release\net10.0-windows\win-x64\data'
}
$project = Join-Path $repo 'src\InputBridge.App\InputBridge.App.csproj'
$staging = Join-Path ([IO.Path]::GetTempPath()) ('anykbtops-publish-' + [guid]::NewGuid().ToString('N'))

Write-Host "Publishing to staging folder..."
dotnet publish $project -c Release -o $staging --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }

# The exe and its DLLs are locked while the app runs. A hard stop is safe: Windows closes the
# ViGEm handle and the virtual pad disappears (verified, docs/COMPATIBILITY.md).
$running = Get-Process -Name 'AnyKBtoPS' -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "Stopping the running AnyKBtoPS..."
    $running | Stop-Process -Force
    $running | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
}

New-Item -ItemType Directory -Force $Destination | Out-Null
$dataDir = Join-Path $Destination 'data'
$firstInstall = -not (Test-Path $dataDir)

# Mirror the new build, but never touch the user's data folder.
robocopy $staging $Destination /MIR /XD $dataDir /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Copying files failed (robocopy $LASTEXITCODE)." }
Remove-Item -Recurse -Force $staging

if ($firstInstall -and (Test-Path $ImportDataFrom)) {
    Write-Host "Copying existing profiles from $ImportDataFrom"
    Copy-Item -Recurse $ImportDataFrom $dataDir
}

$exe = Join-Path $Destination 'AnyKBtoPS.exe'

if (-not $NoShortcuts) {
    $shell = New-Object -ComObject WScript.Shell
    $targets = @(
        (Join-Path ([Environment]::GetFolderPath('Desktop')) 'AnyKBtoPS.lnk'),
        (Join-Path ([Environment]::GetFolderPath('Programs')) 'AnyKBtoPS.lnk')
    )
    foreach ($path in $targets) {
        $link = $shell.CreateShortcut($path)
        $link.TargetPath = $exe
        $link.WorkingDirectory = $Destination
        $link.IconLocation = "$exe,0"
        $link.Description = 'Keyboard and mouse as a virtual controller for PlayStation Remote Play'
        $link.Save()
        Write-Host "Shortcut: $path"
    }
}

Write-Host "Installed: $exe"
if ($Launch) {
    Start-Process $exe -WorkingDirectory $Destination
}
