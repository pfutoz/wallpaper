# MultiMonitor Wallpaper

マルチモニタ環境で「#1 / #2 は単色黒、#3 だけ特定の壁紙」といった構成を簡単に設定し、モニタの電源OFF・切断・再接続・スリープ復帰時にも指定モニタへの表示を自動維持する Windows アプリです。

## 主な機能
- **マルチモニタ個別設定（画像＋単色の混在）**: 単色背景モニタには内部キャッシュの単色 PNG を自動生成し、Windows 標準の `IDesktopWallpaper` API で安定適用します。
- **モニタ切断・復帰時の自動維持**: モニタ番号ではなくハードウェア固有の `MonitorDevicePath` でルールを保存し、ディスプレイ構成変更やスリープ復帰時にアクティブなモニタへ自動再適用します。切断中モニタの設定も保持され、再接続時に復帰します。
- **配置プレビュー＆ドラッグ＆ドロップ**: 実配置に合わせて表示されたモニタ枠へ、ローカル画像ファイルまたはブラウザ上の画像をドラッグ＆ドロップしてプレビューできます。
- **ライブプレビュー＆キャンセル復元**: 実デスクトップへの即時プレビューに対応し、「キャンセル / 元に戻す」ボタンで直前の壁紙状態に完全ロールバックできます。
- **ワンクリック単色黒化**: 「選択中以外をすべて単色黒 (#000000) にする」ボタン搭載。
- **Web画面からの右クリック直接設定**: 同梱の Chrome / Edge 拡張機能（`browser-extension/`）により、Web画像を右クリックして直接特定モニタ（または「指定モニタのみ設定・他は単色黒」）に適用できます。
- **システムトレイ常駐＆エクスプローラー右クリック連携**: ウィンドウを閉じてもトレイで常駐し、Windows スタートアップ登録やエクスプローラーの画像右クリックメニュー登録もアプリ内からワンクリックで切替可能です。

## 起動方法
```powershell
dotnet run --project src/MultiMonitorWallpaper/MultiMonitorWallpaper.csproj -c Release
```
ビルド済み実行ファイルは以下に出力されます：
`src/MultiMonitorWallpaper/bin/Release/net10.0-windows/MultiMonitorWallpaper.exe`

## ブラウザ拡張機能（Chrome / Edge）の読み込み
詳細は `browser-extension/README.md` を参照してください。
1. アプリを起動した状態にします。
2. Chrome で `chrome://extensions/`（Edge は `edge://extensions/`）を開き、「デベロッパー モード」を ON にします。
3. 「パッケージ化されていない拡張機能を読み込む」から `browser-extension` フォルダを選択します。

## インストーラの作成（Inno Setup 6）
以下のコマンドで `.NET 10` 自己完結シングルファイル発行および Windows インストーラ（`dist/MultiMonitorWallpaper-Setup-1.0.0.exe`）をビルドできます。
```powershell
powershell -ExecutionPolicy Bypass -File .\installer\build-installer.ps1
```
