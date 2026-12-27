using System.Runtime.InteropServices;
using System.Windows.Forms;
using MultiMonitorWallpaper.Interop;
using MultiMonitorWallpaper.Models;

namespace MultiMonitorWallpaper.Services;

/// <summary>
/// IDesktopWallpaper・QueryDisplayConfig・Screen API を突き合わせて、
/// 現在アクティブな（電源ON・接続中の）モニタ一覧を取得するサービスです。
/// </summary>
public sealed class MonitorDiscoveryService
{
    /// <summary>
    /// 現在アクティブなモニタ一覧を安定した順序（GDI番号→左→上）で返します。
    /// 切断中・電源OFFのモニタは RECT が取得できないため自動的に除外されます。
    /// </summary>
    public IReadOnlyList<MonitorInfo> GetActiveMonitors()
    {
        var desktopWallpaper = (IDesktopWallpaper)new DesktopWallpaperClass();
        var displayConfigs = DisplayConfigInterop.GetActiveDisplayMetadata();
        var screens = Screen.AllScreens;

        uint count = desktopWallpaper.GetMonitorDevicePathCount();
        var rawMonitors = new List<MonitorInfo>();

        for (uint i = 0; i < count; i++)
        {
            string? devicePath;
            try
            {
                devicePath = desktopWallpaper.GetMonitorDevicePathAt(i);
            }
            catch (COMException)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(devicePath))
            {
                continue;
            }

            NativeRect rect;
            try
            {
                rect = desktopWallpaper.GetMonitorRECT(devicePath);
            }
            catch (COMException)
            {
                // 切断中または非アクティブなモニタは除外する
                continue;
            }

            if (rect.Width <= 0 || rect.Height <= 0)
            {
                continue;
            }

            var meta = displayConfigs.FirstOrDefault(m =>
                string.Equals(m.MonitorDevicePath, devicePath, StringComparison.OrdinalIgnoreCase));

            Screen? matchedScreen = null;
            if (meta is not null && !string.IsNullOrWhiteSpace(meta.GdiDeviceName))
            {
                matchedScreen = screens.FirstOrDefault(s =>
                    string.Equals(s.DeviceName, meta.GdiDeviceName, StringComparison.OrdinalIgnoreCase));
            }

            matchedScreen ??= screens.FirstOrDefault(s =>
                s.Bounds.Left == rect.Left &&
                s.Bounds.Top == rect.Top &&
                s.Bounds.Width == rect.Width &&
                s.Bounds.Height == rect.Height);

            bool isPrimary = matchedScreen?.Primary ?? (rect.Left == 0 && rect.Top == 0);
            string friendlyName = meta?.FriendlyName ?? string.Empty;
            string gdiName = meta?.GdiDeviceName ?? matchedScreen?.DeviceName ?? string.Empty;

            rawMonitors.Add(new MonitorInfo
            {
                DevicePath = devicePath,
                FriendlyName = friendlyName,
                GdiDeviceName = gdiName,
                Bounds = new IntRect(rect.Left, rect.Top, rect.Right, rect.Bottom),
                IsPrimary = isPrimary
            });
        }

        // GDI ディスプレイ番号順（取得できない場合は左→上の座標順）で一貫した番号を振る
        var ordered = rawMonitors
            .OrderBy(m => ExtractGdiNumber(m.GdiDeviceName))
            .ThenBy(m => m.Bounds.Left)
            .ThenBy(m => m.Bounds.Top)
            .Select((m, idx) => new MonitorInfo
            {
                DevicePath = m.DevicePath,
                DisplayIndex = idx + 1,
                FriendlyName = m.FriendlyName,
                GdiDeviceName = m.GdiDeviceName,
                Bounds = m.Bounds,
                IsPrimary = m.IsPrimary
            })
            .ToList();

        return ordered;
    }

    private static int ExtractGdiNumber(string gdiName)
    {
        if (string.IsNullOrWhiteSpace(gdiName))
        {
            return int.MaxValue;
        }

        // 例: \\.\DISPLAY1 -> 1 を抽出
        int digitsStart = gdiName.Length;
        while (digitsStart > 0 && char.IsDigit(gdiName[digitsStart - 1]))
        {
            digitsStart--;
        }

        if (digitsStart < gdiName.Length && int.TryParse(gdiName[digitsStart..], out int num))
        {
            return num;
        }

        return int.MaxValue;
    }
}
