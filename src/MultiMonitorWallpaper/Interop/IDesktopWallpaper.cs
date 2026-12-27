using System.Runtime.InteropServices;

namespace MultiMonitorWallpaper.Interop;

/// <summary>
/// Windows のデスクトップ壁紙の表示位置・拡大縮小方式を表します。
/// </summary>
public enum DesktopWallpaperPosition
{
    Center = 0,
    Tile = 1,
    Stretch = 2,
    Fit = 3,
    Fill = 4,
    Span = 5
}

/// <summary>
/// デスクトップスライドショーのステータスフラグです。
/// </summary>
[Flags]
public enum DesktopSlideshowState
{
    Enabled = 0x01,
    Slideshow = 0x02,
    DisabledByRemoteSession = 0x04
}

/// <summary>
/// Win32 の RECT 構造体（モニタの仮想デスクトップ上の座標範囲）を表します。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeRect
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;

    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

/// <summary>
/// Windows 標準のマルチモニタ壁紙制御用 COM インターフェース（IDesktopWallpaper）定義です。
/// モニタごとの壁紙設定・取得や背景色・配置スタイルの操作を行います。
/// </summary>
[ComImport]
[Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IDesktopWallpaper
{
    /// <summary>指定モニタ（null の場合は全モニタ）に壁紙画像を設定します。</summary>
    void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);

    /// <summary>指定モニタに現在設定されている壁紙画像のパスを取得します。</summary>
    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorID);

    /// <summary>インデックス指定でモニタ固有のデバイスパスを取得します。</summary>
    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetMonitorDevicePathAt(uint monitorIndex);

    /// <summary>システムが認識しているモニタデバイスパス数を取得します。</summary>
    uint GetMonitorDevicePathCount();

    /// <summary>指定モニタの画面座標（RECT）を取得します。切断中モニタでは失敗する場合があります。</summary>
    NativeRect GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorID);

    /// <summary>デスクトップの背景色（COLORREF）を設定します。</summary>
    void SetBackgroundColor(uint color);

    /// <summary>デスクトップの現在の背景色（COLORREF）を取得します。</summary>
    uint GetBackgroundColor();

    /// <summary>壁紙の表示位置（Fill / Fit など）を設定します。</summary>
    void SetPosition(DesktopWallpaperPosition position);

    /// <summary>現在の壁紙表示位置を取得します。</summary>
    DesktopWallpaperPosition GetPosition();

    void SetSlideshow(IntPtr items);
    IntPtr GetSlideshow();
    void SetSlideshowOptions(uint options, uint slideshowTick);
    void GetSlideshowOptions(out uint options, out uint slideshowTick);
    void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string? monitorID, uint direction);
    DesktopSlideshowState GetStatus();
    void Enable([MarshalAs(UnmanagedType.Bool)] bool enable);
}

/// <summary>
/// IDesktopWallpaper を生成するための COM クラス定義です。
/// </summary>
[ComImport]
[Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
public class DesktopWallpaperClass
{
}
