# build.ps1  --  rebuild and publish Spotlight Wallpaper Changer
# Usage:
#   .\build.ps1              build + copy exe to run folder + launch
#   .\build.ps1 -NoLaunch    build + copy only
param(
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'
$src    = $PSScriptRoot
$run    = 'C:\Obslist\SpotlightWallpaperChanger'
$dotnet = 'C:\Users\2408\.dotnet-sdk\dotnet.exe'
$proj   = Join-Path $src 'SpotlightWallpaperChanger.csproj'

if (-not (Test-Path $dotnet)) { throw "dotnet SDK not found: $dotnet" }
if (-not (Test-Path $proj))   { throw "project not found: $proj" }

Get-Process SpotlightWallpaperChanger -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 800

Write-Host '== publishing ==' -ForegroundColor Cyan
& $dotnet publish $proj -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None -v minimal
if ($LASTEXITCODE -ne 0) { throw "publish failed (exit $LASTEXITCODE)" }

$exe = Join-Path $src 'bin\Release\net8.0\win-x64\publish\SpotlightWallpaperChanger.exe'
if (-not (Test-Path $exe)) { throw "published exe not found: $exe" }

New-Item -ItemType Directory -Path $run -Force | Out-Null
Copy-Item $exe -Destination $run -Force

$mb = [math]::Round((Get-Item (Join-Path $run 'SpotlightWallpaperChanger.exe')).Length / 1MB, 2)
Write-Host "== deployed -> $run ($mb MB) ==" -ForegroundColor Green

if (-not $NoLaunch) {
    Start-Process -FilePath (Join-Path $run 'SpotlightWallpaperChanger.exe') -WorkingDirectory $run
    Write-Host '== launched ==' -ForegroundColor Green
}
