using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MultiMonitorWallpaper.Models;
using MultiMonitorWallpaper.Services;

namespace MultiMonitorWallpaper.ViewModels;

/// <summary>
/// ディスプレイ配置キャンバス上の 1 台分のモニタタイルを表す ViewModel です。
/// 選択状態・ドラッグ状態・サムネイル／単色プレビュー表示を管理します。
/// </summary>
public sealed class MonitorTileViewModel : ObservableObject
{
    private double _canvasLeft;
    private double _canvasTop;
    private double _canvasWidth = 220;
    private double _canvasHeight = 130;
    private bool _isSelected;
    private bool _isDragOver;
    private WallpaperMode _mode = WallpaperMode.Unchanged;
    private string? _imagePath;
    private string _solidColorHex = "#000000";
    private ImageFitMode _fitMode = ImageFitMode.Fill;
    private ImageSource? _previewImage;
    private SolidColorBrush _previewBackgroundBrush = new(Colors.Black);

    public MonitorTileViewModel(MonitorInfo monitor, MonitorWallpaperRule? rule, string? currentSystemWallpaperPath)
    {
        Monitor = monitor;
        CurrentSystemWallpaperPath = currentSystemWallpaperPath;

        if (rule is not null)
        {
            _mode = rule.Mode;
            _imagePath = rule.ImagePath;
            _solidColorHex = ImagePreparationService.NormalizeHexColor(rule.SolidColorHex);
            _fitMode = rule.FitMode;
        }

        RefreshVisualPreview();
    }

    public MonitorInfo Monitor { get; }
    public string DevicePath => Monitor.DevicePath;
    public int DisplayIndex => Monitor.DisplayIndex;
    public string DisplayLabel => Monitor.DisplayLabel;
    public string ResolutionLabel => Monitor.ResolutionLabel;
    public bool IsPrimary => Monitor.IsPrimary;
    public string? CurrentSystemWallpaperPath { get; }

    public double CanvasLeft
    {
        get => _canvasLeft;
        set => SetProperty(ref _canvasLeft, value);
    }

    public double CanvasTop
    {
        get => _canvasTop;
        set => SetProperty(ref _canvasTop, value);
    }

    public double CanvasWidth
    {
        get => _canvasWidth;
        set => SetProperty(ref _canvasWidth, value);
    }

    public double CanvasHeight
    {
        get => _canvasHeight;
        set => SetProperty(ref _canvasHeight, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool IsDragOver
    {
        get => _isDragOver;
        set => SetProperty(ref _isDragOver, value);
    }

    public WallpaperMode Mode
    {
        get => _mode;
        set
        {
            if (SetProperty(ref _mode, value))
            {
                RefreshVisualPreview();
                OnPropertyChanged(nameof(ModeSummary));
                OnPropertyChanged(nameof(HasPreviewImage));
            }
        }
    }

    public string? ImagePath
    {
        get => _imagePath;
        set
        {
            if (SetProperty(ref _imagePath, value))
            {
                RefreshVisualPreview();
                OnPropertyChanged(nameof(ModeSummary));
                OnPropertyChanged(nameof(HasPreviewImage));
            }
        }
    }

    public string SolidColorHex
    {
        get => _solidColorHex;
        set
        {
            string normalized = ImagePreparationService.NormalizeHexColor(value);
            if (SetProperty(ref _solidColorHex, normalized))
            {
                RefreshVisualPreview();
                OnPropertyChanged(nameof(ModeSummary));
            }
        }
    }

    public ImageFitMode FitMode
    {
        get => _fitMode;
        set
        {
            if (SetProperty(ref _fitMode, value))
            {
                OnPropertyChanged(nameof(PreviewStretch));
            }
        }
    }

    public ImageSource? PreviewImage
    {
        get => _previewImage;
        private set
        {
            if (SetProperty(ref _previewImage, value))
            {
                OnPropertyChanged(nameof(HasPreviewImage));
            }
        }
    }

    public bool HasPreviewImage => PreviewImage is not null;

    public SolidColorBrush PreviewBackgroundBrush
    {
        get => _previewBackgroundBrush;
        private set => SetProperty(ref _previewBackgroundBrush, value);
    }

    public Stretch PreviewStretch => FitMode switch
    {
        ImageFitMode.Fit => Stretch.Uniform,
        ImageFitMode.Stretch => Stretch.Fill,
        ImageFitMode.Center => Stretch.None,
        _ => Stretch.UniformToFill
    };

    public string ModeSummary => Mode switch
    {
        WallpaperMode.SolidColor => $"単色 {SolidColorHex}",
        WallpaperMode.Image => string.IsNullOrWhiteSpace(ImagePath) ? "画像未選択" : Path.GetFileName(ImagePath),
        _ => "変更なし（現在維持）"
    };

    public MonitorWallpaperRule ToRule() => new()
    {
        MonitorDevicePath = Monitor.DevicePath,
        LastKnownName = Monitor.DisplayLabel,
        LastKnownWidth = Monitor.Bounds.Width,
        LastKnownHeight = Monitor.Bounds.Height,
        Mode = Mode,
        ImagePath = ImagePath,
        SolidColorHex = SolidColorHex,
        FitMode = FitMode,
        UpdatedAtUtc = DateTime.UtcNow
    };

    public void ApplyFromRule(MonitorWallpaperRule? rule)
    {
        if (rule is null)
        {
            _mode = WallpaperMode.Unchanged;
            _imagePath = null;
            _solidColorHex = "#000000";
            _fitMode = ImageFitMode.Fill;
        }
        else
        {
            _mode = rule.Mode;
            _imagePath = rule.ImagePath;
            _solidColorHex = ImagePreparationService.NormalizeHexColor(rule.SolidColorHex);
            _fitMode = rule.FitMode;
        }

        OnPropertyChanged(nameof(Mode));
        OnPropertyChanged(nameof(ImagePath));
        OnPropertyChanged(nameof(SolidColorHex));
        OnPropertyChanged(nameof(FitMode));
        OnPropertyChanged(nameof(PreviewStretch));
        OnPropertyChanged(nameof(ModeSummary));
        RefreshVisualPreview();
    }

    /// <summary>
    /// 現在の設定モード・単色・画像パスに応じてサムネイルおよび背景ブラシを更新します。
    /// </summary>
    public void RefreshVisualPreview()
    {
        try
        {
            var c = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(SolidColorHex);
            var brush = new SolidColorBrush(c);
            brush.Freeze();
            PreviewBackgroundBrush = brush;
        }
        catch
        {
            PreviewBackgroundBrush = System.Windows.Media.Brushes.Black;
        }

        string? pathToShow = Mode switch
        {
            WallpaperMode.Image => ImagePath,
            WallpaperMode.Unchanged => CurrentSystemWallpaperPath,
            _ => null
        };

        if (!string.IsNullOrWhiteSpace(pathToShow) && File.Exists(pathToShow))
        {
            PreviewImage = LoadThumbnail(pathToShow);
        }
        else
        {
            PreviewImage = null;
        }
    }

    /// <summary>
    /// ファイルロックを避けるためメモリ上へ即時読み込み（OnLoad）して凍結済みのサムネイル画像を生成します。
    /// </summary>
    private static BitmapImage? LoadThumbnail(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.DecodePixelWidth = 640;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>
/// 現在切断中（電源OFF）だが保存済みルールを保持しているモニタの表示項目です。
/// </summary>
public sealed class OfflineMonitorRuleItem
{
    public required string MonitorDevicePath { get; init; }
    public required string DisplayName { get; init; }
    public required string Summary { get; init; }
}
