# MultiMonitor Wallpaper

マルチモニタ環境で **「#1 / #2 は単色黒、#3 だけ特定の壁紙」** といった構成を直感的に設定し、モニタの電源OFF・切断・再接続・スリープ復帰時にも指定モニタへの表示を自動維持する Windows 向けデスクトップアプリです。

![MultiMonitor Wallpaper スクリーンショット](docs/screenshot.png)

## 主な機能

- **マルチモニタ個別設定（画像＋単色の混在）**: 単色背景モニタには内部キャッシュの単色 PNG を自動生成し、Windows 標準の `IDesktopWallpaper` API で安定適用します。
- **モニタ切断・電源OFF・復帰時の自動維持**: モニタ番号（`#1/#2`）ではなくハードウェア固有の `MonitorDevicePath` でルールを保存し、ディスプレイ構成変更やスリープ復帰時に現在アクティブなモニタへ自動再適用します。切断中モニタの設定も保持され、再接続時に自動復帰します。
- **配置プレビュー＆ドラッグ＆ドロップ**: 実際の配置・解像度比で描画されたモニタ枠へ、ローカル画像ファイルまたはブラウザ上の画像をドラッグ＆ドロップしてプレビューできます。
- **ライブプレビュー＆キャンセル復元**: 実デスクトップへの即時プレビューに対応し、「キャンセル / 元に戻す」ボタンで直前の壁紙状態に完全ロールバックできます。
- **ワンクリック単色黒化**: 「選択中以外をすべて単色黒 (#000000) にする」ボタンを搭載。
- **モニタ別の画像フィット**: Fill / Fit / Stretch / Center / Tile をモニタごとに個別指定可能（解像度に合わせてキャッシュ画像を自動生成）。
- **Web 画面からの右クリック直接設定**: 同梱の Chrome / Edge 拡張機能（`browser-extension/`）により、Web 画像を右クリックして特定モニタ（または「指定モニタのみ設定・他は単色黒」）へ 1 クリックで適用できます。
- **システムトレイ常駐＆エクスプローラー右クリック連携**: ウィンドウを閉じてもトレイに常駐し、Windows スタートアップ登録やエクスプローラーの画像右クリックメニュー登録もアプリ内からワンクリックで切替できます。

---

## インストール方法

### 方法 1: インストーラからインストール（おすすめ）
.NET ランタイム同梱の自己完結型インストーラのため、追加ランタイム不要ですぐに使い始められます。

1. [Releases ページ](https://github.com/pfutoz/wallpaper/releases/latest) から **`MultiMonitorWallpaper-Setup-1.0.0.exe`** をダウンロードします。
2. ダウンロードしたインストーラを実行し、画面の案内に従ってインストールします（管理者権限不要）。
   - インストール時に「デスクトップショートカット作成」「Windows 起動時にトレイ常駐で自動開始」を選択できます。
3. スタートメニューまたはデスクトップから **MultiMonitor Wallpaper** を起動します。

### 方法 2: ソースコードからビルドして実行
- **必要環境**: Windows 10 / 11 (x64)、[.NET 10 SDK](https://dotnet.microsoft.com/)

```powershell
git clone https://github.com/pfutoz/wallpaper.git
cd wallpaper
dotnet run --project src/MultiMonitorWallpaper/MultiMonitorWallpaper.csproj -c Release
```

#### インストーラを自分でビルドする場合
[Inno Setup 6](https://jrsoftware.org/isinfo.php) をインストールした状態で以下を実行すると、`dist/MultiMonitorWallpaper-Setup-1.0.0.exe` が生成されます。

```powershell
powershell -ExecutionPolicy Bypass -File .\installer\build-installer.ps1
```

---

## ブラウザ拡張機能（Chrome / Edge）の導入方法

Web ページ上の画像を右クリックして直接特定モニタの壁紙に設定できます（詳細は [browser-extension/README.md](browser-extension/README.md) を参照）。

1. **MultiMonitor Wallpaper** アプリを起動した状態にします（バックグラウンドで `127.0.0.1:48765` のローカル API が稼働します）。
2. Chrome で `chrome://extensions/`（Edge は `edge://extensions/`）を開き、**「デベロッパー モード」** を ON にします。
3. **「パッケージ化されていない拡張機能を読み込む」**（Edge は「展開して読み込み」）をクリックし、インストール先フォルダ内の `browser-extension`（またはリポジトリの `browser-extension`）フォルダを選択します。
4. Web 画面上の画像を右クリックすると **「マルチモニタ壁紙に設定」** メニューが表示されます。

---

## プロジェクト構成

```text
├── src/MultiMonitorWallpaper/     # WPF デスクトップアプリ本体 (.NET 10)
│   ├── Interop/                   # IDesktopWallpaper COM / QueryDisplayConfig P/Invoke
│   ├── Models/                    # モニタ情報・ルール・スナップショット・設定モデル
│   ├── Services/                  # 壁紙適用・画像キャッシュ・構成監視・ローカル HTTP API
│   ├── ViewModels/                # MVVM ViewModel（プレビュー・適用・ロールバック）
│   └── Views/                     # ライトテーマ UI・実配置キャンバス・D&D
├── browser-extension/             # Chrome / Edge 拡張機能 (Manifest V3)
├── installer/                     # Inno Setup 6 スクリプトおよびビルドスクリプト
├── tests/MultiMonitorWallpaper.Tests/ # コアロジック検証用テストランナー
└── docs/screenshot.png            # アプリスクリーンショット
```
