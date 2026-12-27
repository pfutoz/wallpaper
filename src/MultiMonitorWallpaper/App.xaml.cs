using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using MultiMonitorWallpaper.Services;
using MultiMonitorWallpaper.ViewModels;
using MultiMonitorWallpaper.Views;

namespace MultiMonitorWallpaper;

/// <summary>
/// アプリケーションのエントリポイントおよびライフサイクル管理クラスです。
/// 二重起動防止（Mutex）、サービス初期化、ローカル HTTP API 起動、システムトレイ常駐を管理します。
/// </summary>
public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private NotifyIcon? _trayIcon;
    private DisplayWatcherService? _watcherService;
    private LocalApiServerService? _apiServerService;
    private MainWindow? _mainWindow;
    private MainViewModel? _viewModel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, @"Global\MultiMonitorWallpaper_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            System.Windows.MessageBox.Show(
                "MultiMonitor Wallpaper はすでに起動しています（システムトレイをご確認ください）。",
                "MultiMonitor Wallpaper",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        AppPaths.EnsureDirectories();

        var settingsStore = new SettingsStore();
        var settings = settingsStore.Load();
        var discoveryService = new MonitorDiscoveryService();
        var wallpaperService = new DesktopWallpaperService();
        var imagePrepService = new ImagePreparationService();
        var startupService = new StartupService();
        var explorerMenuService = new ExplorerContextMenuService();
        _watcherService = new DisplayWatcherService();
        _apiServerService = new LocalApiServerService();

        _viewModel = new MainViewModel(
            discoveryService,
            wallpaperService,
            imagePrepService,
            settingsStore,
            startupService,
            explorerMenuService,
            _apiServerService);

        _apiServerService.GetMonitorsHandler = () => _viewModel.GetActiveMonitorsSnapshot();
        _apiServerService.SetWallpaperHandler = req => _viewModel.HandleWebWallpaperRequestAsync(req);
        _apiServerService.RevertHandler = () => _viewModel.HandleRevertRequestAsync();

        if (settings.LocalApiEnabled)
        {
            _apiServerService.Start(settings.LocalApiPort);
        }

        _watcherService.DisplayConfigurationChanged += (_, _) =>
        {
            Dispatcher.InvokeAsync(() => _viewModel.OnDisplayConfigurationChanged());
        };

        _mainWindow = new MainWindow(_viewModel, _watcherService);
        _viewModel.Initialize();

        SetupTrayIcon();

        bool startMinimized = e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
        string? openImagePath = ParseArgumentValue(e.Args, "--open-image");

        if (!string.IsNullOrWhiteSpace(openImagePath) && File.Exists(openImagePath))
        {
            ShowMainWindow();
            _viewModel.AssignImageToSelected(openImagePath);
        }
        else if (!startMinimized)
        {
            ShowMainWindow();
        }
    }

    private void SetupTrayIcon()
    {
        _trayIcon = new NotifyIcon
        {
            Text = "MultiMonitor Wallpaper",
            Icon = CreateAppIcon(),
            Visible = true
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("設定画面を開く", null, (_, _) => Dispatcher.Invoke(ShowMainWindow));
        menu.Items.Add("今すぐ壁紙を再適用", null, (_, _) => Dispatcher.Invoke(() => _viewModel?.ReapplySavedRulesToActiveMonitors()));
        menu.Items.Add("直前の壁紙に戻す", null, (_, _) => Dispatcher.Invoke(() => _viewModel?.CancelAndRevert()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("終了", null, (_, _) => Dispatcher.Invoke(ExitApplication));

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(ShowMainWindow);
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }
        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }
        _mainWindow.Activate();
    }

    private void ExitApplication()
    {
        _mainWindow?.AllowRealClose();
        _mainWindow?.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _apiServerService?.Dispose();
        _watcherService?.Dispose();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    private static string? ParseArgumentValue(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        return null;
    }

    private static Icon CreateAppIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            using var bgBrush = new SolidBrush(Color.FromArgb(24, 30, 44));
            using var accentBrush = new SolidBrush(Color.FromArgb(79, 140, 255));
            using var borderPen = new Pen(Color.FromArgb(147, 197, 253), 2);

            // マルチモニタ壁紙を表現する2画面シルエットを描画
            g.FillRectangle(bgBrush, 2, 6, 13, 16);
            g.DrawRectangle(borderPen, 2, 6, 13, 16);

            g.FillRectangle(accentBrush, 17, 6, 13, 16);
            g.DrawRectangle(borderPen, 17, 6, 13, 16);

            // モニタスタンド
            g.FillRectangle(Brushes.LightSlateGray, 6, 23, 5, 2);
            g.FillRectangle(Brushes.LightSlateGray, 21, 23, 5, 2);
        }

        IntPtr hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }
}
