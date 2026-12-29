# Builds and runs the logic tests of RIR_PluginManager. Revit and Rhino are not needed.
#   powershell -ExecutionPolicy Bypass -File .\tests\run-tests.ps1                    # .NET Framework 4.8, .NET 8, .NET 10
#   powershell -ExecutionPolicy Bypass -File .\tests\run-tests.ps1 -DotNet 10 -Only t7
# Needs .NET 10 SDK; the .NET 8 run also needs .NET 8 Desktop Runtime. The first build downloads packages from nuget.org.
# Tests work in %TEMP%\RIR_PluginManager.Tests only; the real %APPDATA% is not touched.
param(
    [ValidateSet("48", "8", "10")][string[]]$DotNet = @("48", "8", "10"),
    [string[]]$Only = @()         # test sets: t7, t8, t9, t9b, t10, t11, t12 (.NET Framework only), t13
)
$ErrorActionPreference = "Stop"
$proj = Join-Path $PSScriptRoot "RIR_PluginManager.Tests.csproj"
$tfms = @{ "48" = "net48"; "8" = "net8.0-windows"; "10" = "net10.0-windows" }

dotnet build $proj -c Release
if ($LASTEXITCODE -ne 0) { throw "Build failed, see messages above." }

$failed = @()
foreach ($d in $DotNet) {
    & (Join-Path $PSScriptRoot "bin\Release\$($tfms[$d])\RIR_PluginManager.Tests.exe") @Only
    if ($LASTEXITCODE -ne 0) { $failed += $tfms[$d] }
}
if ($failed) { Write-Host "TESTS FAILED: $($failed -join ', ')" -ForegroundColor Red; exit 1 }
Write-Host "ALL TESTS PASSED" -ForegroundColor Green
exit 0
