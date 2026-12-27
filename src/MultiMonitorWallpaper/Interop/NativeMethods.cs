namespace MultiMonitorWallpaper.Interop;

/// <summary>
/// ウィンドウメッセージ監視に使用する Win32 定数定義です。
/// </summary>
public static class NativeMethods
{
    /// <summary>ディスプレイ解像度やマルチモニタ構成が変更された際に通知されます。</summary>
    public const int WM_DISPLAYCHANGE = 0x007E;

    /// <summary>ハードウェアデバイスの着脱時に通知されます。</summary>
    public const int WM_DEVICECHANGE = 0x0219;

    /// <summary>電源状態の変更（スリープ・復帰など）時に通知されます。</summary>
    public const int WM_POWERBROADCAST = 0x0218;

    /// <summary>スリープ・休止状態から自動復帰した際のパラメータです。</summary>
    public const int PBT_APMRESUMEAUTOMATIC = 0x0012;

    /// <summary>ユーザー操作によりサスペンドから復帰した際のパラメータです。</summary>
    public const int PBT_APMRESUMESUSPEND = 0x0007;
}
