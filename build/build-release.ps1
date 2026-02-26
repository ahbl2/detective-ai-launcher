# Build and publish DetectiveAILauncher as self-contained Windows x64 (folder output).
# End users do NOT need .NET runtime or SDK installed.
# Requires: .NET 8 SDK on the build machine.

$ErrorActionPreference = "Stop"
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$RootDir = Split-Path -Parent $ScriptDir
$PublishDir = Join-Path (Join-Path $RootDir "publish") "win-x64"

Write-Host "DetectiveAILauncher - Release publish (win-x64, self-contained)" -ForegroundColor Cyan
Set-Location $RootDir

Write-Host "Restoring..." -ForegroundColor Yellow
dotnet restore DetectiveAILauncher.sln

Write-Host "Building Release..." -ForegroundColor Yellow
dotnet build DetectiveAILauncher.sln -c Release --no-incremental

Write-Host "Publishing (win-x64, self-contained, ReadyToRun)..." -ForegroundColor Yellow
dotnet publish DetectiveAILauncher\DetectiveAILauncher.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -o $PublishDir `
  /p:PublishReadyToRun=true `
  /p:PublishTrimmed=false

Write-Host "Done. Output: $PublishDir" -ForegroundColor Green
Write-Host "Copy this folder to the target Windows machine and run DetectiveAILauncher.exe" -ForegroundColor Gray
