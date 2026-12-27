using System.IO;
using System.Runtime.InteropServices;
using MultiMonitorWallpaper.Interop;
using MultiMonitorWallpaper.Models;

namespace MultiMonitorWallpaper.Services;

/// <summary>
/// Windows の IDesktopWallpaper COM API をラップし、モニタ別壁紙適用および
/// キャンセル復元用のスナップショット取得・復元を行うサービスです。
/// </summary>
public sealed class DesktopWallpaperService
{
    /// <summary>
    /// 現在の Windows 上の背景色・配置方式・全アクティブモニタの壁紙パスを記録します。
    /// </summary>
    public WallpaperSnapshot CaptureSnapshot(IReadOnlyList<MonitorInfo> activeMonitors)
    {
        var api = (IDesktopWallpaper)new DesktopWallpaperClass();
        var wallpapers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var monitor in activeMonitors)
        {
            try
            {
                string currentPath = api.GetWallpaper(monitor.DevicePath) ?? string.Empty;
                wallpapers[monitor.DevicePath] = currentPath;
            }
            catch (COMException)
            {
                wallpapers[monitor.DevicePath] = string.Empty;
            }
        }

        uint bgColor = 0;
        DesktopWallpaperPosition pos = DesktopWallpaperPosition.Fill;
        try { bgColor = api.GetBackgroundColor(); } catch (COMException) { }
        try { pos = api.GetPosition(); } catch (COMException) { }

        return new WallpaperSnapshot
        {
            BackgroundColorRef = bgColor,
            Position = pos,
            MonitorWallpapers = wallpapers
        };
    }

    /// <summary>
    /// 記録しておいたスナップショットの状態へ Windows の壁紙設定を復元します。
    /// </summary>
    public void RestoreSnapshot(WallpaperSnapshot snapshot, IReadOnlyList<MonitorInfo> activeMonitors)
    {
        var api = (IDesktopWallpaper)new DesktopWallpaperClass();
        try
        {
            api.SetBackgroundColor(snapshot.BackgroundColorRef);
        }
        catch (COMException) { }

        try
        {
            api.SetPosition(snapshot.Position);
        }
        catch (COMException) { }

        foreach (var monitor in activeMonitors)
        {
            if (snapshot.MonitorWallpapers.TryGetValue(monitor.DevicePath, out string? path))
            {
                try
                {
                    api.SetWallpaper(monitor.DevicePath, path ?? string.Empty);
                }
                catch (COMException) { }
            }
        }
    }

    /// <summary>
    /// 指定モニタに現在適用されている壁紙ファイルパスを取得します。
    /// </summary>
    public string GetCurrentWallpaperPath(string monitorDevicePath)
    {
        var api = (IDesktopWallpaper)new DesktopWallpaperClass();
        try
        {
            return api.GetWallpaper(monitorDevicePath) ?? string.Empty;
        }
        catch (COMException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// 現在アクティブなモニタに対してのみ、対応する保存済みルールを適用します。
    /// 切断中モニタのルールには触れないため、モニタ電源OFF時でも別モニタへ壁紙が移動しません。
    /// </summary>
    public void ApplyRulesToActiveMonitors(
        IReadOnlyList<MonitorInfo> activeMonitors,
        IReadOnlyDictionary<string, MonitorWallpaperRule> rules,
        ImagePreparationService imagePrep)
    {
        if (activeMonitors.Count == 0)
        {
            return;
        }

        var api = (IDesktopWallpaper)new DesktopWallpaperClass();

        // モニタ別解像度に事前レンダリングした画像・単色画像が 1:1 で収まるよう Fill に統一する
        try
        {
            if (api.GetPosition() != DesktopWallpaperPosition.Fill)
            {
                api.SetPosition(DesktopWallpaperPosition.Fill);
            }
        }
        catch (COMException) { }

        foreach (var monitor in activeMonitors)
        {
            if (!rules.TryGetValue(monitor.DevicePath, out var rule))
            {
                continue;
            }

            ApplySingleRule(api, monitor, rule, imagePrep);
        }
    }

    /// <summary>
    /// 単一モニタへルールを即時適用します（ライブプレビュー等で使用）。
    /// </summary>
    public void ApplyRuleToMonitor(
        MonitorInfo monitor,
        MonitorWallpaperRule rule,
        ImagePreparationService imagePrep)
    {
        var api = (IDesktopWallpaper)new DesktopWallpaperClass();
        try
        {
            if (api.GetPosition() != DesktopWallpaperPosition.Fill)
            {
                api.SetPosition(DesktopWallpaperPosition.Fill);
            }
        }
        catch (COMException) { }

        ApplySingleRule(api, monitor, rule, imagePrep);
    }

    private static void ApplySingleRule(
        IDesktopWallpaper api,
        MonitorInfo monitor,
        MonitorWallpaperRule rule,
        ImagePreparationService imagePrep)
    {
        switch (rule.Mode)
        {
            case WallpaperMode.SolidColor:
            {
                string solidPath = imagePrep.EnsureSolidColorImage(rule.SolidColorHex);
                TrySetWallpaper(api, monitor.DevicePath, solidPath);
                break;
            }

            case WallpaperMode.Image:
            {
                if (!string.IsNullOrWhiteSpace(rule.ImagePath) && File.Exists(rule.ImagePath))
                {
                    string preparedPath = imagePrep.PrepareMonitorImage(
                        rule.ImagePath,
                        monitor.Bounds.Width,
                        monitor.Bounds.Height,
                        rule.FitMode,
                        rule.SolidColorHex);
                    TrySetWallpaper(api, monitor.DevicePath, preparedPath);
                }
                break;
            }

            case WallpaperMode.Unchanged:
            default:
                break;
        }
    }

    private static void TrySetWallpaper(IDesktopWallpaper api, string monitorDevicePath, string imagePath)
    {
        try
        {
            api.SetWallpaper(monitorDevicePath, imagePath);
        }
        catch (COMException)
        {
            // 適用途中でモニタが切断された場合などは安全に無視する
        }
    }
}
