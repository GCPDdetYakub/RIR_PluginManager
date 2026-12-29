# Builds release archives of RIR_PluginManager for every Revit version into .\release\
# Run from the project folder (next to RIR_PluginManager.csproj):
#   powershell -ExecutionPolicy Bypass -File .\make-release.ps1
# Revit API DLLs for the .NET 8 builds (2025.0-2025.4, 2026.0-2026.4) are taken from
# $Net8ApiRoot\2025-net8 and $Net8ApiRoot\2026-net8 (e.g. extracted from Nice3point.Revit.Api.* packages).
# A variant whose RevitAPI.dll is not found is skipped with a warning.
param(
    [string]$Net8ApiRoot = "C:\Tools\RevitAPI",
    [string]$OutDir = (Join-Path $PSScriptRoot "release")
)
$ErrorActionPreference = "Stop"
$proj = Join-Path $PSScriptRoot "RIR_PluginManager.csproj"
$addin = Join-Path $PSScriptRoot "RIR_PluginManager.addin"
$version = ([xml](Get-Content $proj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
Write-Host "RIR_PluginManager $version"

$variants = @(
    @{ Year = 2021; Net = "48"; Revit = "2021" },
    @{ Year = 2022; Net = "48"; Revit = "2022" },
    @{ Year = 2023; Net = "48"; Revit = "2023" },
    @{ Year = 2024; Net = "48"; Revit = "2024" },
    @{ Year = 2025; Net = "8";  Revit = "2025.0-2025.4"; Dir = (Join-Path $Net8ApiRoot "2025-net8") },
    @{ Year = 2025; Net = "10"; Revit = "2025.5+" },
    @{ Year = 2026; Net = "8";  Revit = "2026.0-2026.4"; Dir = (Join-Path $Net8ApiRoot "2026-net8") },
    @{ Year = 2026; Net = "10"; Revit = "2026.5+" },
    @{ Year = 2027; Net = "10"; Revit = "2027" }
)

New-Item -ItemType Directory -Force $OutDir | Out-Null
$stage = Join-Path $env:TEMP "RIR_PluginManager_release"
$done = @(); $skipped = @()

foreach ($v in $variants) {
    $name = "R_$($v.Revit)"
    $dir = if ($v.Dir) { $v.Dir } else { "C:\Program Files\Autodesk\Revit $($v.Year)" }
    if (-not (Test-Path (Join-Path $dir "RevitAPI.dll"))) {
        Write-Warning "$name skipped: RevitAPI.dll not found in $dir"
        $skipped += $name
        continue
    }

    Write-Host "=== $name (.NET $($v.Net), Revit API from $dir) ===" -ForegroundColor Cyan
    $bin = Join-Path $PSScriptRoot "bin\release\$($v.Year)-net$($v.Net)"
    if (Test-Path $bin) { Remove-Item $bin -Recurse -Force }
    dotnet build $proj -c Release "-p:RevitVersion=$($v.Year)" "-p:RevitDotNet=$($v.Net)" "-p:RevitDir=$dir" -o $bin
    if ($LASTEXITCODE -ne 0) { throw "Build failed: $name" }

    # Archive layout: RIR_PluginManager.addin + RIR_PluginManager\*.dll + font licenses (no Revit API, no .pdb)
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    $inner = Join-Path $stage "RIR_PluginManager"
    New-Item -ItemType Directory -Force $inner | Out-Null
    Copy-Item $addin $stage
    Get-ChildItem $bin -File -Filter *.dll | Where-Object { $_.Name -notlike "RevitAPI*" } | Copy-Item -Destination $inner
    # Licenses of the fonts embedded in the DLL (SIL OFL requires them to accompany the font)
    Copy-Item (Join-Path $PSScriptRoot "Fonts\*-OFL.txt") $inner

    # RIR_PluginManager_v1.17.0_R_2024.zip, RIR_PluginManager_v1.17.0_R_2025.0-2025.4.zip, ..._R_2025.5+.zip
    $zip = Join-Path $OutDir "RIR_PluginManager_v$($version)_$name.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zip
    $done += $zip
}

Write-Host ""
Write-Host "Created:" -ForegroundColor Green
$done | ForEach-Object { Write-Host "  $_" }
if ($skipped) { Write-Host "Skipped: $($skipped -join ', ')" -ForegroundColor Yellow }
