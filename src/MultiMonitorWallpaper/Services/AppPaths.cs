using System.IO;

namespace MultiMonitorWallpaper.Services;

/// <summary>
/// アプリケーションが使用するデータ保存先・キャッシュディレクトリパスを一元管理します。
/// </summary>
public static class AppPaths
{
    /// <summary>アプリデータルート（%LocalAppData%\MultiMonitorWallpaper）。</summary>
    public static string AppDataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MultiMonitorWallpaper");

    /// <summary>設定 JSON ファイルのパス。</summary>
    public static string SettingsFilePath => Path.Combine(AppDataDir, "settings.json");

    /// <summary>単色塗りつぶし用 PNG のキャッシュディレクトリ。</summary>
    public static string SolidCacheDir => Path.Combine(AppDataDir, "cache", "solid");

    /// <summary>モニタ別フィット変換済み PNG のキャッシュディレクトリ。</summary>
    public static string FittedCacheDir => Path.Combine(AppDataDir, "cache", "fitted");

    /// <summary>ブラウザ拡張・Web D&amp;D 経由で保存した画像の格納先ディレクトリ。</summary>
    public static string WebImagesDir => Path.Combine(AppDataDir, "web-images");

    /// <summary>必要なディレクトリをすべて作成します。</summary>
    public static void EnsureDirectories()
    {
        Directory.CreateDirectory(AppDataDir);
        Directory.CreateDirectory(SolidCacheDir);
        Directory.CreateDirectory(FittedCacheDir);
        Directory.CreateDirectory(WebImagesDir);
    }
}
