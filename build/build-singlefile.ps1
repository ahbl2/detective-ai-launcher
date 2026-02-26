# Publish as single-file executable (win-x64). Optional; folder publish is the default and more reliable with WPF + tray.
# If single-file causes issues (e.g. tray icon, native deps), use build-release.ps1 instead.

$ErrorActionPreference = "Stop"
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$RootDir = Split-Path -Parent $ScriptDir
$PublishDir = Join-Path (Join-Path (Join-Path $RootDir "publish") "singlefile") "win-x64"

Write-Host "DetectiveAILauncher - Single-file publish (win-x64)" -ForegroundColor Cyan
Set-Location $RootDir

Write-Host "Restoring..." -ForegroundColor Yellow
dotnet restore DetectiveAILauncher.sln

Write-Host "Publishing (single-file, self-contained, ReadyToRun)..." -ForegroundColor Yellow
dotnet publish DetectiveAILauncher\DetectiveAILauncher.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -o $PublishDir `
  /p:PublishSingleFile=true `
  /p:PublishReadyToRun=true `
  /p:PublishTrimmed=false `
  /p:IncludeNativeLibrariesForSelfExtract=true

Write-Host "Done. Output: $PublishDir" -ForegroundColor Green
Write-Host "If the single .exe has issues (tray, startup), use build-release.ps1 for folder publish." -ForegroundColor Gray
