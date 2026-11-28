# Builds Couch for installation: tests → single-file publish → installer (Inno Setup, if available).
# Usage: powershell -ExecutionPolicy Bypass -File build\publish.ps1 [-Version 0.1.0] [-SkipTests]
param(
    [string]$Version,
    [switch]$SkipTests
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (-not $Version) {
    [xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
    $Version = @($props.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0].Trim()
}
Write-Output "Couch $Version"

if (-not $SkipTests) {
    dotnet test (Join-Path $root 'tests\Couch.Core.Tests') -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
}

$publishDir = Join-Path $root 'artifacts\publish'
if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }
# The Release build runs npm ci + npm run build in Couch.Web itself and embeds the web into Couch.exe.
$releaseDate = Get-Date -Format 'yyyy-MM-dd'
dotnet publish (Join-Path $root 'src\Couch.Host\Couch.Host.csproj') -c Release -o $publishDir "-p:Version=$Version" "-p:ReleaseDate=$releaseDate"
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
Get-ChildItem $publishDir | Select-Object Name, Length | Format-Table | Out-String | Write-Output

# Safeguard: the dev tool tools/theme-builder (fake backend, previews) must not end up in the app.
$wwwroot = Join-Path $root 'src\Couch.Host\wwwroot'
$leak = Get-ChildItem $wwwroot -Recurse -File | Select-String -SimpleMatch 'couch-theme-builder' -List
if ($leak) { throw "wwwroot contains code from tools/theme-builder: $($leak.Path -join ', ')" }

$iscc = Get-Command iscc -ErrorAction SilentlyContinue
$candidates = @(@(
    $(if ($iscc) { $iscc.Source }),
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) })

if ($candidates) {
    & $candidates[0] "/DAppVersion=$Version" (Join-Path $root 'installer\couch.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Building the installer failed.' }
    Write-Output "Installer: $(Join-Path $root "artifacts\CouchSetup-$Version.exe")"
} else {
    Write-Warning 'Inno Setup 6 not found, the installer was not built. Install it: winget install JRSoftware.InnoSetup'
    Write-Output "Standalone Couch.exe is in $publishDir"
}
