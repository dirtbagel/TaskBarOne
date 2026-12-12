<#
.SYNOPSIS
    Builds the TaskBarOne setup file: artifacts\TaskBarOne-Setup-<version>.exe.

.DESCRIPTION
    Publishes a self-contained, precompiled (ReadyToRun) Release build, so the setup works on a PC
    without .NET installed, then packs it with Inno Setup 6 (installer\TaskBarOne.iss).
    Install Inno Setup with:  winget install JRSoftware.InnoSetup
#>
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$publish = Join-Path $root 'artifacts\publish'

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 not found. Install it with: winget install JRSoftware.InnoSetup' }

$version = ([xml](Get-Content (Join-Path $root 'src\TaskBarOne\TaskBarOne.csproj'))).Project.PropertyGroup.Version | Select-Object -First 1

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
Write-Host "Building TaskBarOne $version..."
dotnet publish (Join-Path $root 'src\TaskBarOne') -c Release -r win-x64 --self-contained true `
    -p:PublishReadyToRun=true -p:SatelliteResourceLanguages=en -o $publish --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

Write-Host 'Packing the setup...'
& $iscc /Q "/DAppVersion=$version" "/DSourceDir=$publish" (Join-Path $root 'installer\TaskBarOne.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed.' }

$setup = Join-Path $root "artifacts\TaskBarOne-Setup-$version.exe"
Write-Host ("Done: {0} ({1:0.0} MB)" -f $setup, ((Get-Item $setup).Length / 1MB))
