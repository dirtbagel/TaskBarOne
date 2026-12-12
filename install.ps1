<#
.SYNOPSIS
    Builds TaskBarOne and installs it to %LOCALAPPDATA%\Programs\TaskBarOne for daily use.

.DESCRIPTION
    Publishes a Release build, precompiled (ReadyToRun) so it starts faster and uses less memory,
    stops any running copy, copies the new build in, points "Start with Windows" at the installed
    copy if it's turned on, and starts it.

.EXAMPLE
    ./install.ps1              # build, install, start
    ./install.ps1 -NoStart     # build and install only
    ./install.ps1 -Uninstall   # stop, remove start-with-Windows and the installed files
#>
param(
    [switch]$NoStart,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\TaskBarOne'
$exe = Join-Path $installDir 'TaskBarOne.exe'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

function Stop-TaskBarOne {
    $running = Get-Process TaskBarOne -ErrorAction SilentlyContinue
    if (-not $running) { return }
    Write-Host 'Stopping TaskBarOne...'
    # The main process ends; its watchdog then brings the stock taskbar back and exits.
    $running | Stop-Process -Force
    for ($i = 0; $i -lt 20 -and (Get-Process TaskBarOne -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 250 }
}

if ($Uninstall) {
    Stop-TaskBarOne
    Remove-ItemProperty -Path $runKey -Name TaskBarOne -ErrorAction SilentlyContinue
    if (Test-Path $installDir) { Remove-Item $installDir -Recurse -Force }
    Write-Host "Uninstalled. Your settings and pins are kept in $env:LOCALAPPDATA\TaskBarOne."
    return
}

$staging = Join-Path ([IO.Path]::GetTempPath()) 'TaskBarOne-publish'
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }

Write-Host 'Building...'
dotnet publish (Join-Path $PSScriptRoot 'src\TaskBarOne') -c Release -r win-x64 --self-contained false `
    -p:PublishReadyToRun=true -o $staging --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

Stop-TaskBarOne

Write-Host "Installing to $installDir..."
if (Test-Path $installDir) { Remove-Item $installDir -Recurse -Force }
Copy-Item $staging $installDir -Recurse
Remove-Item $staging -Recurse -Force

# Keep start-with-Windows pointing at the installed copy (it may point at a development build).
if (Get-ItemProperty -Path $runKey -Name TaskBarOne -ErrorAction SilentlyContinue) {
    Set-ItemProperty -Path $runKey -Name TaskBarOne -Value "`"$exe`""
    Write-Host 'Start with Windows now uses the installed copy.'
}

if (-not $NoStart) {
    Start-Process $exe
    Write-Host 'TaskBarOne is running.'
}
