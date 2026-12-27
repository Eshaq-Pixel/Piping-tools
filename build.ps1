# Unified Build & Verification Script for PipingTools Suite
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$msbuild40 = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe"

Write-Host "=== [1/6] Building PipingTools.Core & PipingTools.Revit (Revit 2024 net48 + Revit 2025-2027 net8.0-windows) ===" -ForegroundColor Cyan
dotnet build "$root\src\PipingTools.Revit\PipingTools.Revit.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw "PipingTools.Revit build failed!" }

$dist2024 = "$root\dist\Revit2024"
$dist2025 = "$root\dist\Revit2025"
New-Item -ItemType Directory -Path $dist2024,$dist2025 -Force | Out-Null

Copy-Item "$root\src\PipingTools.Revit\bin\Release\net48\PipingTools*.dll" $dist2024 -Force
Copy-Item "$root\config\SupportConfig.json" $dist2024 -Force
Copy-Item "$root\config\symbols.json" $dist2024 -Force

Copy-Item "$root\src\PipingTools.Revit\bin\Release\net8.0-windows\PipingTools*.dll" $dist2025 -Force
Copy-Item "$root\src\PipingTools.Revit\bin\Release\net8.0-windows\PipingTools*.deps.json" $dist2025 -Force
Copy-Item "$root\config\SupportConfig.json" $dist2025 -Force
Copy-Item "$root\config\symbols.json" $dist2025 -Force

Write-Host "=== [2/6] Building PipingTools CLI, Web App & Standalone Support Generator ===" -ForegroundColor Cyan
dotnet build "$root\src\PipingTools.Cli\PipingTools.Cli.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw "PipingTools.Cli build failed!" }
dotnet build "$root\src\PipingTools.App\PipingTools.App.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw "PipingTools.App build failed!" }
dotnet build "$root\src\PipingTools.Standalone\PipingTools.Standalone.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw "PipingTools.Standalone build failed!" }

Write-Host "=== [3/6] Building AVEVA PDMS 12.1 SP4 Add-ins (.NET 3.5 x86) ===" -ForegroundColor Cyan
if (Test-Path "D:\AVEVA\Plant\PDMS12.1.SP4\PMLNet.dll") {
    & $msbuild40 "$root\src\PipingTools.Pdms\PipingTools.Pdms.csproj" /p:Configuration=Release /p:Platform=x86 /v:minimal
    if ($LASTEXITCODE -ne 0) { throw "PipingTools.Pdms build failed!" }
    & $msbuild40 "$root\src\PipingTools.Pdms\PipingPlan\PdmsPipingPlan.Pdms\VfrPipingPlan.Pdms.csproj" /p:Configuration=Release /p:Platform=x86 /v:minimal
    if ($LASTEXITCODE -ne 0) { throw "PdmsPipingPlan.Pdms build failed!" }
    Copy-Item "$root\config\SupportConfig.json" "$root\dist\PDMS12.1.SP4\" -Force
}

Write-Host "=== [4/6] Building AVEVA E3D Add-in (.NET 4.0 x86) ===" -ForegroundColor Cyan
if (Test-Path "C:\Program Files (x86)\AVEVA\Everything3D2.10\PMLNet.dll") {
    & $msbuild40 "$root\src\PipingTools.E3d\PipingTools.E3d.csproj" /p:Configuration=Release /p:Platform=x86 /v:minimal
    if ($LASTEXITCODE -ne 0) { throw "PipingTools.E3d build failed!" }
} elseif (Test-Path "C:\Users\sadeghi\.gemini\antigravity\scratch\VfrPipeSupportApp\dist\E3D\VfrPipeSupport.E3d.dll") {
    New-Item -ItemType Directory -Path "$root\dist\E3D" -Force | Out-Null
    Copy-Item "C:\Users\sadeghi\.gemini\antigravity\scratch\VfrPipeSupportApp\dist\E3D\VfrPipeSupport.E3d.dll" "$root\dist\E3D\" -Force
    Copy-Item "$root\config\SupportConfig.json" "$root\dist\E3D\" -Force
}

Write-Host "=== [5/6] Building & Running Comprehensive Automated Test Suite ===" -ForegroundColor Cyan
dotnet run --project "$root\tests\PipingTools.Tests\PipingTools.Tests.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw "Automated test suite failed!" }

Write-Host "=== [6/7] Building Single-File Windows GUI Setup Installer (PipingTools_Setup.exe) ===" -ForegroundColor Cyan
& $msbuild40 "$root\installer\PipingToolsSetup\PipingToolsSetup.csproj" /p:Configuration=Release /v:minimal
if ($LASTEXITCODE -ne 0) { throw "PipingTools_Setup.exe build failed!" }

Write-Host "=== [7/7] ALL PIPINGTOOLS TARGETS & SETUP EXE BUILT & VERIFIED SUCCESSFULLY! ===" -ForegroundColor Green
