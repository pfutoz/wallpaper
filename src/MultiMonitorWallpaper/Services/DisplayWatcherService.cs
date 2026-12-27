using Microsoft.Win32;

namespace MultiMonitorWallpaper.Services;

/// <summary>
/// ディスプレイ構成変更（モニタ着脱・解像度変更）およびスリープ復帰を監視し、
/// デバウンス処理で連続イベントをまとめて通知するサービスです。
/// </summary>
public sealed class DisplayWatcherService : IDisposable
{
    private readonly System.Timers.Timer _debounceTimer;
    private bool _disposed;

    public event EventHandler? DisplayConfigurationChanged;

    public DisplayWatcherService(double debounceMilliseconds = 850)
    {
        _debounceTimer = new System.Timers.Timer(debounceMilliseconds)
        {
            AutoReset = false
        };
        _debounceTimer.Elapsed += (_, _) => DisplayConfigurationChanged?.Invoke(this, EventArgs.Empty);

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    /// <summary>
    /// ウィンドウメッセージ（WM_DISPLAYCHANGE 等）受信時にデバウンスタイマーを再スタートします。
    /// </summary>
    public void NotifyDisplayChangeSignal()
    {
        if (_disposed) return;
        _debounceTimer.Stop();
        _debounceTimer.Start();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        NotifyDisplayChangeSignal();
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            NotifyDisplayChangeSignal();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _debounceTimer.Stop();
        _debounceTimer.Dispose();
    }
}
