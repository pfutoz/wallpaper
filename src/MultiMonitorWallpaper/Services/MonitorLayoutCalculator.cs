using MultiMonitorWallpaper.Models;

namespace MultiMonitorWallpaper.Services;

/// <summary>
/// キャンバス上のスケーリング済みモニタ矩形座標を表します。
/// </summary>
public sealed record ScaledMonitorLayout(
    string DevicePath,
    double Left,
    double Top,
    double Width,
    double Height);

/// <summary>
/// 複数モニタの物理座標（負座標を含む）をアスペクト比維持のままキャンバス内へ中央スケーリング配置します。
/// </summary>
public static class MonitorLayoutCalculator
{
    public static IReadOnlyList<ScaledMonitorLayout> Calculate(
        IReadOnlyList<MonitorInfo> monitors,
        double canvasWidth,
        double canvasHeight,
        double padding = 28)
    {
        if (monitors.Count == 0 || canvasWidth <= padding * 2 || canvasHeight <= padding * 2)
        {
            return Array.Empty<ScaledMonitorLayout>();
        }

        int minX = monitors.Min(m => m.Bounds.Left);
        int minY = monitors.Min(m => m.Bounds.Top);
        int maxX = monitors.Max(m => m.Bounds.Right);
        int maxY = monitors.Max(m => m.Bounds.Bottom);

        double totalW = Math.Max(1, maxX - minX);
        double totalH = Math.Max(1, maxY - minY);

        double availW = canvasWidth - padding * 2;
        double availH = canvasHeight - padding * 2;

        double scale = Math.Min(availW / totalW, availH / totalH);

        double renderedW = totalW * scale;
        double renderedH = totalH * scale;
        double offsetX = (canvasWidth - renderedW) / 2.0;
        double offsetY = (canvasHeight - renderedH) / 2.0;

        var list = new List<ScaledMonitorLayout>(monitors.Count);
        foreach (var m in monitors)
        {
            double x = offsetX + (m.Bounds.Left - minX) * scale;
            double y = offsetY + (m.Bounds.Top - minY) * scale;
            double w = Math.Max(60, m.Bounds.Width * scale);
            double h = Math.Max(40, m.Bounds.Height * scale);
            list.Add(new ScaledMonitorLayout(m.DevicePath, x, y, w, h));
        }

        return list;
    }
}
