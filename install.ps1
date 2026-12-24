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
    ./install.ps1 -Test        # try this build beside the installed one, which comes back when you quit it
#>
param(
    [switch]$NoStart,
    [switch]$Uninstall,
    [switch]$Test
)

$ErrorActionPreference = 'Stop'
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\TaskBarOne'
$exe = Join-Path $installDir 'TaskBarOne.exe'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$session = (Get-Process -Id $PID).SessionId

# This user's TaskBarOne processes: the taskbar itself, and its watchdog.
function Get-TaskBarOne {
    Get-CimInstance Win32_Process -Filter "Name = 'TaskBarOne.exe'" | Where-Object SessionId -eq $session
}

function Stop-TaskBarOne {
    if (-not (Get-TaskBarOne)) { return }
    Write-Host 'Stopping TaskBarOne...'
    # Only the main process is ended. Its watchdog then brings the stock taskbar back and exits by itself;
    # ending both would leave the PC with no taskbar.
    Get-TaskBarOne | Where-Object CommandLine -notmatch '--watchdog' |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    for ($i = 0; $i -lt 80; $i++) {
        if (-not (Get-TaskBarOne)) { return }
        Start-Sleep -Milliseconds 250
    }
    throw 'TaskBarOne is still closing, so nothing was changed. Wait a moment and try again.'
}

if ($Uninstall) {
    Stop-TaskBarOne
    Remove-ItemProperty -Path $runKey -Name TaskBarOne -ErrorAction SilentlyContinue
    if (Test-Path $installDir) { Remove-Item $installDir -Recurse -Force }
    Write-Host "Uninstalled. Your settings and pins are kept in $env:LOCALAPPDATA\TaskBarOne."
    return
}

$staging = Join-Path ([IO.Path]::GetTempPath()) $(if ($Test) { 'TaskBarOne-test' } else { 'TaskBarOne-publish' })
if ($Test -and (Get-TaskBarOne | Where-Object CommandLine -match '--test')) { Stop-TaskBarOne } # it holds the files built below
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }

Write-Host 'Building...'
dotnet publish (Join-Path $PSScriptRoot 'src\TaskBarOne') -c Release -r win-x64 --self-contained false `
    -p:PublishReadyToRun=true -o $staging --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

if ($Test) {
    # Only one taskbar can run at a time, so the installed one makes way and returns afterwards. The test copy
    # starts from the everyday settings the first time, then keeps its own.
    $everyday = Join-Path $env:LOCALAPPDATA 'TaskBarOne'
    $testData = Join-Path $env:LOCALAPPDATA 'TaskBarOne Test'
    if (-not (Test-Path $testData)) {
        New-Item $testData -ItemType Directory | Out-Null
        'settings.json', 'pins.json' | ForEach-Object { Join-Path $everyday $_ } | Where-Object { Test-Path $_ } |
            Copy-Item -Destination $testData
    }
    try {
        Stop-TaskBarOne
        Write-Host 'The test copy is running. Quit it (right-click the bar, or Ctrl+Alt+Shift+Q) to go back.'
        # Not Start-Process -Wait, which would also wait for every app opened from the test taskbar.
        $copy = Start-Process (Join-Path $staging 'TaskBarOne.exe') -ArgumentList '--test' -PassThru
        Wait-Process -Id $copy.Id -ErrorAction SilentlyContinue
    }
    finally {
        Stop-TaskBarOne # the script was interrupted, or the watchdog is still tidying up
        if (Test-Path $exe) {
            Start-Process $exe
            Write-Host 'The installed TaskBarOne is running again.'
        }
    }
    return
}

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
