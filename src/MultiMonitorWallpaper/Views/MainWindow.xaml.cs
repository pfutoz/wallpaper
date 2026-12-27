using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using MultiMonitorWallpaper.Interop;
using MultiMonitorWallpaper.Services;
using MultiMonitorWallpaper.ViewModels;

namespace MultiMonitorWallpaper.Views;

/// <summary>
/// メインウィンドウのコードビハインドです。
/// Win32 メッセージフック（WM_DISPLAYCHANGE / WM_POWERBROADCAST）、トレイ格納、
/// ローカル画像および Web 画像 URL のドラッグ＆ドロップ処理を担当します。
/// </summary>
public partial class MainWindow : Window
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".gif", ".tif", ".tiff"
    };

    private readonly MainViewModel _viewModel;
    private readonly DisplayWatcherService _watcherService;
    private bool _allowClose;

    public MainWindow(MainViewModel viewModel, DisplayWatcherService watcherService)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _watcherService = watcherService;
        DataContext = _viewModel;

        SourceInitialized += OnSourceInitialized;
    }

    public void AllowRealClose()
    {
        _allowClose = true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            // ×ボタンでは終了せずシステムトレイへ格納し、壁紙の自動維持とブラウザ連携APIを継続する
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            source.AddHook(WndProc);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_DISPLAYCHANGE ||
            (msg == NativeMethods.WM_POWERBROADCAST &&
             (wParam.ToInt32() == NativeMethods.PBT_APMRESUMEAUTOMATIC || wParam.ToInt32() == NativeMethods.PBT_APMRESUMESUSPEND)))
        {
            _watcherService.NotifyDisplayChangeSignal();
        }

        return IntPtr.Zero;
    }

    private void LayoutCanvasHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _viewModel.UpdateCanvasLayout(e.NewSize.Width, e.NewSize.Height);
    }

    private void MonitorTile_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MonitorTileViewModel tile })
        {
            bool multi = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            _viewModel.SelectTile(tile, multi);
            e.Handled = true;
        }
    }

    private void MonitorTile_DragEnter(object sender, System.Windows.DragEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MonitorTileViewModel tile })
        {
            if (HasDroppableImageOrUrl(e.Data))
            {
                tile.IsDragOver = true;
                e.Effects = System.Windows.DragDropEffects.Copy;
            }
            else
            {
                e.Effects = System.Windows.DragDropEffects.None;
            }
            e.Handled = true;
        }
    }

    private void MonitorTile_DragOver(object sender, System.Windows.DragEventArgs e)
    {
        e.Effects = HasDroppableImageOrUrl(e.Data)
            ? System.Windows.DragDropEffects.Copy
            : System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void MonitorTile_DragLeave(object sender, System.Windows.DragEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MonitorTileViewModel tile })
        {
            tile.IsDragOver = false;
        }
    }

    private async void MonitorTile_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: MonitorTileViewModel tile })
        {
            return;
        }

        tile.IsDragOver = false;
        e.Handled = true;

        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] files)
            {
                string? imageFile = files.FirstOrDefault(IsSupportedImageFile);
                if (imageFile is not null)
                {
                    _viewModel.AssignImageToTile(tile, imageFile);
                    return;
                }
            }
        }

        string? url = ExtractUrlFromDragData(e.Data);
        if (!string.IsNullOrWhiteSpace(url))
        {
            await _viewModel.DropWebUrlOnTileAsync(tile, url);
        }
    }

    private void BrowseImageButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "壁紙にする画像を選択",
            Filter = "画像ファイル|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.gif;*.tif;*.tiff|すべてのファイル|*.*"
        };

        if (dialog.ShowDialog(this) == true)
        {
            _viewModel.AssignImageToSelected(dialog.FileName);
        }
    }

    private void PickColorButton_Click(object sender, RoutedEventArgs e)
    {
        using var colorDialog = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            Color = ImagePreparationService.ParseDrawingColor(_viewModel.HexColorInput)
        };

        if (colorDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            string hex = $"#{colorDialog.Color.R:X2}{colorDialog.Color.G:X2}{colorDialog.Color.B:X2}";
            _viewModel.SetSolidColorForSelected(hex);
        }
    }

    private static bool HasDroppableImageOrUrl(System.Windows.IDataObject data)
    {
        if (data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            if (data.GetData(System.Windows.DataFormats.FileDrop) is string[] files &&
                files.Any(IsSupportedImageFile))
            {
                return true;
            }
        }

        return !string.IsNullOrWhiteSpace(ExtractUrlFromDragData(data));
    }

    private static bool IsSupportedImageFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
        string ext = Path.GetExtension(path);
        return SupportedExtensions.Contains(ext);
    }

    private static string? ExtractUrlFromDragData(System.Windows.IDataObject data)
    {
        if (data.GetDataPresent(System.Windows.DataFormats.UnicodeText))
        {
            string? text = data.GetData(System.Windows.DataFormats.UnicodeText) as string;
            if (IsHttpUrl(text)) return text!.Trim();
        }

        if (data.GetDataPresent(System.Windows.DataFormats.Text))
        {
            string? text = data.GetData(System.Windows.DataFormats.Text) as string;
            if (IsHttpUrl(text)) return text!.Trim();
        }

        return null;
    }

    private static bool IsHttpUrl(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
