# Sestaví Couch pro instalaci: testy → publikace jako jeden soubor → instalátor (Inno Setup, je-li k dispozici).
# Použití: powershell -ExecutionPolicy Bypass -File build\publish.ps1 [-Version 0.1.0] [-SkipTests]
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
    if ($LASTEXITCODE -ne 0) { throw 'Testy selhaly.' }
}

$publishDir = Join-Path $root 'artifacts\publish'
if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }
# Release build sám spustí npm ci + npm run build v Couch.Web a vloží web do Couch.exe.
$releaseDate = Get-Date -Format 'yyyy-MM-dd'
dotnet publish (Join-Path $root 'src\Couch.Host\Couch.Host.csproj') -c Release -o $publishDir "-p:Version=$Version" "-p:ReleaseDate=$releaseDate"
if ($LASTEXITCODE -ne 0) { throw 'Publikace selhala.' }
Get-ChildItem $publishDir | Select-Object Name, Length | Format-Table | Out-String | Write-Output

# Pojistka: vývojový nástroj tools/theme-builder (falešný backend, náhledy) nesmí skončit v aplikaci.
$wwwroot = Join-Path $root 'src\Couch.Host\wwwroot'
$leak = Get-ChildItem $wwwroot -Recurse -File | Select-String -SimpleMatch 'couch-theme-builder' -List
if ($leak) { throw "Ve wwwroot je kód z tools/theme-builder: $($leak.Path -join ', ')" }

$iscc = Get-Command iscc -ErrorAction SilentlyContinue
$candidates = @(@(
    $(if ($iscc) { $iscc.Source }),
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) })

if ($candidates) {
    & $candidates[0] "/DAppVersion=$Version" (Join-Path $root 'installer\couch.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Sestavení instalátoru selhalo.' }
    Write-Output "Instalátor: $(Join-Path $root "artifacts\CouchSetup-$Version.exe")"
} else {
    Write-Warning 'Inno Setup 6 nebyl nalezen, instalátor se nesestavil. Nainstaluj ho: winget install JRSoftware.InnoSetup'
    Write-Output "Samostatný Couch.exe je v $publishDir"
}
