using System.Text.Json.Serialization;

namespace MultiMonitorWallpaper.Models;

/// <summary>
/// 整数座標で表される矩形（モニタの仮想画面上の位置とサイズ）です。
/// </summary>
public sealed record IntRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

/// <summary>
/// 現在アクティブに接続されているモニタの情報モデルです。
/// </summary>
public sealed class MonitorInfo
{
    /// <summary>EDID 等を含む Windows 固有のモニタデバイスパス（永続化キー）。</summary>
    public required string DevicePath { get; init; }

    /// <summary>UI 上の表示番号（1 始まり: #1, #2, ...）。</summary>
    public int DisplayIndex { get; init; }

    /// <summary>モニタの製品名（例: DELL U2723QE）。</summary>
    public string FriendlyName { get; init; } = string.Empty;

    /// <summary>GDI デバイス名（例: \\.\DISPLAY1）。</summary>
    public string GdiDeviceName { get; init; } = string.Empty;

    /// <summary>仮想デスクトップ上の座標範囲。</summary>
    public required IntRect Bounds { get; init; }

    /// <summary>プライマリ（主）ディスプレイかどうか。</summary>
    public bool IsPrimary { get; init; }

    /// <summary>UI 表示用のラベル文字列。</summary>
    public string DisplayLabel => string.IsNullOrWhiteSpace(FriendlyName)
        ? $"モニタ #{DisplayIndex}"
        : $"#{DisplayIndex} {FriendlyName}";

    /// <summary>解像度の表示文字列。</summary>
    public string ResolutionLabel => $"{Bounds.Width} x {Bounds.Height}";
}

/// <summary>
/// 各モニタに対する壁紙設定モードを表します。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WallpaperMode
{
    /// <summary>アプリの管理対象外とし、現在の壁紙を維持します。</summary>
    Unchanged,

    /// <summary>指定された画像ファイルを壁紙として設定します。</summary>
    Image,

    /// <summary>指定された単色（例: #000000 黒）で塗りつぶします。</summary>
    SolidColor
}

/// <summary>
/// モニタごとの画像フィット（拡大縮小・配置）方式です。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ImageFitMode
{
    /// <summary>アスペクト比を維持して画面全体を覆います（はみ出し部分はトリミング）。</summary>
    Fill,

    /// <summary>アスペクト比を維持して画像全体が収まるように表示します。</summary>
    Fit,

    /// <summary>画面サイズに合わせて縦横に引き伸ばします。</summary>
    Stretch,

    /// <summary>拡大縮小せず中央に配置します。</summary>
    Center,

    /// <summary>画像をタイル状に並べて表示します。</summary>
    Tile
}

/// <summary>
/// 1台のモニタに紐づく壁紙設定ルール（JSON 永続化対象）です。
/// </summary>
public sealed class MonitorWallpaperRule
{
    public required string MonitorDevicePath { get; set; }
    public string LastKnownName { get; set; } = string.Empty;
    public int LastKnownWidth { get; set; }
    public int LastKnownHeight { get; set; }
    public WallpaperMode Mode { get; set; } = WallpaperMode.Unchanged;
    public string? ImagePath { get; set; }
    public string SolidColorHex { get; set; } = "#000000";
    public ImageFitMode FitMode { get; set; } = ImageFitMode.Fill;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>設定ルールのディープコピーを作成します。</summary>
    public MonitorWallpaperRule Clone() => new()
    {
        MonitorDevicePath = MonitorDevicePath,
        LastKnownName = LastKnownName,
        LastKnownWidth = LastKnownWidth,
        LastKnownHeight = LastKnownHeight,
        Mode = Mode,
        ImagePath = ImagePath,
        SolidColorHex = SolidColorHex,
        FitMode = FitMode,
        UpdatedAtUtc = UpdatedAtUtc
    };
}

/// <summary>
/// 「キャンセル / 元に戻す」機能のための、適用前 Windows 壁紙状態のスナップショットです。
/// </summary>
public sealed class WallpaperSnapshot
{
    public uint BackgroundColorRef { get; init; }
    public Interop.DesktopWallpaperPosition Position { get; init; }
    public Dictionary<string, string> MonitorWallpapers { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// アプリ全体の設定および全モニタ分のルールを保持する永続化モデルです。
/// </summary>
public sealed class AppSettings
{
    public bool LivePreviewEnabled { get; set; } = true;
    public bool AutoMaintainEnabled { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public bool StartMinimized { get; set; } = false;
    public bool LocalApiEnabled { get; set; } = true;
    public int LocalApiPort { get; set; } = 48765;
    public Dictionary<string, MonitorWallpaperRule> Rules { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
