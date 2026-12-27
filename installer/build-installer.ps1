# MultiMonitor Wallpaper 自己完結ビルド + Inno Setup インストーラ生成スクリプト
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repoRoot "src\MultiMonitorWallpaper\MultiMonitorWallpaper.csproj"
$publishDir = Join-Path $repoRoot "publish\win-x64"
$issPath = Join-Path $PSScriptRoot "MultiMonitorWallpaper.iss"

Write-Host "[1/3] 既存の publish 出力をクリーンアップしています..." -ForegroundColor Cyan
if (Test-Path $publishDir) {
    Remove-Item -Recurse -Force $publishDir
}

Write-Host "[2/3] .NET 10 自己完結シングルファイル発行 (win-x64) を実行しています..." -ForegroundColor Cyan
dotnet publish $projectPath `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o $publishDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish に失敗しました。"
}

Write-Host "[3/3] Inno Setup 6 でインストーラをコンパイルしています..." -ForegroundColor Cyan
$isccCandidates = @(
    (Get-Command iscc -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -ErrorAction SilentlyContinue),
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) }

$iscc = $isccCandidates | Select-Object -First 1
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) が見つかりませんでした。Inno Setup 6 をインストールしてください。"
}

& $iscc $issPath
if ($LASTEXITCODE -ne 0) {
    throw "ISCC.exe のコンパイルに失敗しました。"
}

$setupExe = Join-Path $repoRoot "dist\MultiMonitorWallpaper-Setup-1.0.0.exe"
Write-Host "完了: $setupExe" -ForegroundColor Green
