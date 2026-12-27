# MultiMonitor Wallpaper self-contained publish & Inno Setup installer build script
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repoRoot "src\MultiMonitorWallpaper\MultiMonitorWallpaper.csproj"
$publishDir = Join-Path $repoRoot "publish\win-x64"
$issPath = Join-Path $PSScriptRoot "MultiMonitorWallpaper.iss"

Write-Host "[1/3] Cleaning previous publish output..." -ForegroundColor Cyan
if (Test-Path $publishDir) {
    Remove-Item -Recurse -Force $publishDir
}

Write-Host "[2/3] Publishing .NET 10 self-contained single-file app (win-x64)..." -ForegroundColor Cyan
dotnet publish $projectPath `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o $publishDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed."
}

Write-Host "[3/3] Compiling Inno Setup 6 installer..." -ForegroundColor Cyan
$isccCandidates = @(
    (Get-Command iscc -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -ErrorAction SilentlyContinue),
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) }

$iscc = $isccCandidates | Select-Object -First 1
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) was not found. Please install Inno Setup 6."
}

& $iscc $issPath
if ($LASTEXITCODE -ne 0) {
    throw "ISCC.exe compilation failed."
}

$setupExe = Join-Path $repoRoot "dist\MultiMonitorWallpaper-Setup-1.0.0.exe"
Write-Host "Done: $setupExe" -ForegroundColor Green
