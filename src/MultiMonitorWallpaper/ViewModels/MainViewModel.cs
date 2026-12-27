using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using MultiMonitorWallpaper.Models;
using MultiMonitorWallpaper.Services;

namespace MultiMonitorWallpaper.ViewModels;

/// <summary>
/// メイン画面全体の状態管理を行う ViewModel です。
/// モニタ検出・選択・D&amp;Dプレビュー・適用保存・キャンセル復元・構成変更時の自動維持・ブラウザAPI連携を統括します。
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly MonitorDiscoveryService _discoveryService;
    private readonly DesktopWallpaperService _wallpaperService;
    private readonly ImagePreparationService _imagePrepService;
    private readonly SettingsStore _settingsStore;
    private readonly StartupService _startupService;
    private readonly ExplorerContextMenuService _explorerMenuService;
    private readonly LocalApiServerService _apiServerService;

    private AppSettings _settings;
    private WallpaperSnapshot? _committedSnapshot;
    private Dictionary<string, MonitorWallpaperRule> _committedRules = new(StringComparer.OrdinalIgnoreCase);

    private MonitorTileViewModel? _selectedTile;
    private bool _hasUnsavedChanges;
    private string _statusMessage = "準備完了";
    private string _hexColorInput = "#000000";
    private double _lastCanvasWidth = 760;
    private double _lastCanvasHeight = 420;
    private bool _suppressSelectionSync;

    public MainViewModel(
        MonitorDiscoveryService discoveryService,
        DesktopWallpaperService wallpaperService,
        ImagePreparationService imagePrepService,
        SettingsStore settingsStore,
        StartupService startupService,
        ExplorerContextMenuService explorerMenuService,
        LocalApiServerService apiServerService)
    {
        _discoveryService = discoveryService;
        _wallpaperService = wallpaperService;
        _imagePrepService = imagePrepService;
        _settingsStore = settingsStore;
        _startupService = startupService;
        _explorerMenuService = explorerMenuService;
        _apiServerService = apiServerService;

        _settings = _settingsStore.Load();
        _committedRules = CloneRules(_settings.Rules);

        RefreshMonitorsCommand = new RelayCommand(RefreshMonitors);
        ApplyCommand = new RelayCommand(ApplyAndSave);
        CancelRevertCommand = new RelayCommand(CancelAndRevert);
        SetSolidBlackCommand = new RelayCommand(() => SetSolidColorForSelected("#000000"));
        SetSolidDarkGrayCommand = new RelayCommand(() => SetSolidColorForSelected("#1E1E1E"));
        SetOthersBlackCommand = new RelayCommand(SetOthersSolidBlack, () => SelectedTile is not null && MonitorTiles.Count > 1);
        ApplyHexColorCommand = new RelayCommand(() => SetSolidColorForSelected(HexColorInput));
        SetUnchangedCommand = new RelayCommand(SetSelectedUnchanged);
        ReapplySavedCommand = new RelayCommand(ReapplySavedRulesToActiveMonitors);
        RemoveOfflineRuleCommand = new RelayCommand(p => RemoveOfflineRule(p as string));
    }

    public ObservableCollection<MonitorTileViewModel> MonitorTiles { get; } = new();
    public ObservableCollection<OfflineMonitorRuleItem> OfflineRules { get; } = new();

    public IReadOnlyList<ImageFitMode> FitModes { get; } = Enum.GetValues<ImageFitMode>();

    public RelayCommand RefreshMonitorsCommand { get; }
    public RelayCommand ApplyCommand { get; }
    public RelayCommand CancelRevertCommand { get; }
    public RelayCommand SetSolidBlackCommand { get; }
    public RelayCommand SetSolidDarkGrayCommand { get; }
    public RelayCommand SetOthersBlackCommand { get; }
    public RelayCommand ApplyHexColorCommand { get; }
    public RelayCommand SetUnchangedCommand { get; }
    public RelayCommand ReapplySavedCommand { get; }
    public RelayCommand RemoveOfflineRuleCommand { get; }

    public MonitorTileViewModel? SelectedTile
    {
        get => _selectedTile;
        set
        {
            if (SetProperty(ref _selectedTile, value))
            {
                _suppressSelectionSync = true;
                HexColorInput = value?.SolidColorHex ?? "#000000";
                _suppressSelectionSync = false;

                OnPropertyChanged(nameof(HasSelection));
                OnPropertyChanged(nameof(SelectedCountLabel));
                OnPropertyChanged(nameof(SelectedFitMode));
                OnPropertyChanged(nameof(IsSelectedImageMode));
                OnPropertyChanged(nameof(IsSelectedSolidMode));
                OnPropertyChanged(nameof(IsSelectedUnchangedMode));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasSelection => SelectedTile is not null;

    public string SelectedCountLabel
    {
        get
        {
            int count = MonitorTiles.Count(t => t.IsSelected);
            if (count == 0) return "モニタをクリックして選択";
            if (count == 1 && SelectedTile is not null) return $"{SelectedTile.DisplayLabel} ({SelectedTile.ResolutionLabel})";
            return $"{count} 台のモニタを選択中";
        }
    }

    public bool IsSelectedImageMode => SelectedTile?.Mode == WallpaperMode.Image;
    public bool IsSelectedSolidMode => SelectedTile?.Mode == WallpaperMode.SolidColor;
    public bool IsSelectedUnchangedMode => SelectedTile?.Mode == WallpaperMode.Unchanged;

    public ImageFitMode SelectedFitMode
    {
        get => SelectedTile?.FitMode ?? ImageFitMode.Fill;
        set
        {
            if (_suppressSelectionSync || SelectedTile is null) return;
            foreach (var tile in GetSelectedTiles())
            {
                tile.FitMode = value;
            }
            OnPropertyChanged();
            MarkDirtyAndLivePreview();
        }
    }

    public string HexColorInput
    {
        get => _hexColorInput;
        set => SetProperty(ref _hexColorInput, value);
    }

    public bool LivePreviewEnabled
    {
        get => _settings.LivePreviewEnabled;
        set
        {
            if (_settings.LivePreviewEnabled != value)
            {
                _settings.LivePreviewEnabled = value;
                _settingsStore.Save(_settings);
                OnPropertyChanged();
                if (value && HasUnsavedChanges)
                {
                    ApplyDraftLivePreview();
                }
            }
        }
    }

    public bool AutoMaintainEnabled
    {
        get => _settings.AutoMaintainEnabled;
        set
        {
            if (_settings.AutoMaintainEnabled != value)
            {
                _settings.AutoMaintainEnabled = value;
                _settingsStore.Save(_settings);
                OnPropertyChanged();
            }
        }
    }

    public bool StartWithWindows
    {
        get => _startupService.IsEnabled();
        set
        {
            _startupService.SetEnabled(value, startMinimized: true);
            _settings.StartWithWindows = value;
            _settingsStore.Save(_settings);
            OnPropertyChanged();
            StatusMessage = value ? "Windows 起動時にトレイ常駐で自動開始します。" : "スタートアップ登録を解除しました。";
        }
    }

    public bool ExplorerContextMenuEnabled
    {
        get => _explorerMenuService.IsRegistered();
        set
        {
            if (value)
            {
                _explorerMenuService.Register();
                StatusMessage = "エクスプローラーの画像右クリックメニューに登録しました。";
            }
            else
            {
                _explorerMenuService.Unregister();
                StatusMessage = "エクスプローラーの右クリックメニューを解除しました。";
            }
            OnPropertyChanged();
        }
    }

    public bool LocalApiRunning => _apiServerService.IsRunning;
    public string LocalApiStatusText => _apiServerService.IsRunning
        ? $"ブラウザ連携API: 稼働中 (127.0.0.1:{_apiServerService.Port})"
        : "ブラウザ連携API: 停止中";

    public bool HasUnsavedChanges
    {
        get => _hasUnsavedChanges;
        private set
        {
            if (SetProperty(ref _hasUnsavedChanges, value))
            {
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public void Initialize()
    {
        RefreshMonitors();
        OnPropertyChanged(nameof(LocalApiRunning));
        OnPropertyChanged(nameof(LocalApiStatusText));

        // 自動維持が有効かつ保存済みルールがある場合は、起動時にアクティブモニタへ再適用する
        if (_settings.AutoMaintainEnabled && _committedRules.Count > 0)
        {
            ReapplySavedRulesToActiveMonitors();
        }
    }

    public IReadOnlyList<MonitorInfo> GetActiveMonitorsSnapshot()
    {
        return _discoveryService.GetActiveMonitors();
    }

    public void RefreshMonitors()
    {
        var activeMonitors = _discoveryService.GetActiveMonitors();
        _committedSnapshot = _wallpaperService.CaptureSnapshot(activeMonitors);

        string? prevSelectedPath = SelectedTile?.DevicePath;
        MonitorTiles.Clear();

        foreach (var monitor in activeMonitors)
        {
            _committedRules.TryGetValue(monitor.DevicePath, out var savedRule);
            string currentPath = _wallpaperService.GetCurrentWallpaperPath(monitor.DevicePath);
            var tile = new MonitorTileViewModel(monitor, savedRule, currentPath);
            MonitorTiles.Add(tile);
        }

        UpdateCanvasLayout(_lastCanvasWidth, _lastCanvasHeight);
        RebuildOfflineRules(activeMonitors);

        var toSelect = MonitorTiles.FirstOrDefault(t => string.Equals(t.DevicePath, prevSelectedPath, StringComparison.OrdinalIgnoreCase))
            ?? MonitorTiles.FirstOrDefault();

        if (toSelect is not null)
        {
            SelectTile(toSelect, multiSelect: false);
        }
        else
        {
            SelectedTile = null;
        }

        HasUnsavedChanges = false;
        StatusMessage = $"{activeMonitors.Count} 台のアクティブなモニタを検出しました。";
    }

    public void UpdateCanvasLayout(double width, double height)
    {
        if (width <= 80 || height <= 80) return;
        _lastCanvasWidth = width;
        _lastCanvasHeight = height;

        var monitors = MonitorTiles.Select(t => t.Monitor).ToList();
        var layouts = MonitorLayoutCalculator.Calculate(monitors, width, height, padding: 28);

        foreach (var layout in layouts)
        {
            var tile = MonitorTiles.FirstOrDefault(t => string.Equals(t.DevicePath, layout.DevicePath, StringComparison.OrdinalIgnoreCase));
            if (tile is not null)
            {
                tile.CanvasLeft = layout.Left;
                tile.CanvasTop = layout.Top;
                tile.CanvasWidth = layout.Width;
                tile.CanvasHeight = layout.Height;
            }
        }
    }

    public void SelectTile(MonitorTileViewModel tile, bool multiSelect)
    {
        if (!multiSelect)
        {
            foreach (var t in MonitorTiles)
            {
                t.IsSelected = ReferenceEquals(t, tile);
            }
            SelectedTile = tile;
        }
        else
        {
            tile.IsSelected = !tile.IsSelected;
            if (!tile.IsSelected && ReferenceEquals(SelectedTile, tile))
            {
                SelectedTile = MonitorTiles.FirstOrDefault(t => t.IsSelected);
            }
            else if (tile.IsSelected)
            {
                SelectedTile = tile;
            }
        }

        OnPropertyChanged(nameof(SelectedCountLabel));
        RelayCommand.RaiseCanExecuteChanged();
    }

    public void AssignImageToTile(MonitorTileViewModel tile, string imagePath)
    {
        if (!File.Exists(imagePath))
        {
            StatusMessage = "画像ファイルが見つかりませんでした。";
            return;
        }

        tile.Mode = WallpaperMode.Image;
        tile.ImagePath = imagePath;

        if (!tile.IsSelected)
        {
            SelectTile(tile, multiSelect: false);
        }
        else
        {
            NotifySelectionModeChanged();
        }

        MarkDirtyAndLivePreview(tile);
        StatusMessage = $"{tile.DisplayLabel} に画像「{Path.GetFileName(imagePath)}」をプレビュー設定しました。";
    }

    public void AssignImageToSelected(string imagePath)
    {
        var targets = GetSelectedTiles();
        if (targets.Count == 0) return;

        foreach (var tile in targets)
        {
            tile.Mode = WallpaperMode.Image;
            tile.ImagePath = imagePath;
        }

        NotifySelectionModeChanged();
        MarkDirtyAndLivePreview();
        StatusMessage = $"{targets.Count} 台のモニタに画像「{Path.GetFileName(imagePath)}」を設定しました。";
    }

    public async Task DropWebUrlOnTileAsync(MonitorTileViewModel tile, string url)
    {
        try
        {
            StatusMessage = "Web 画像をダウンロード中...";
            string savedPath = await _imagePrepService.DownloadWebImageAsync(url);
            AssignImageToTile(tile, savedPath);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Web 画像の取得に失敗しました: {ex.Message}";
        }
    }

    public void SetSolidColorForSelected(string hexColor)
    {
        var targets = GetSelectedTiles();
        if (targets.Count == 0) return;

        string normalized = ImagePreparationService.NormalizeHexColor(hexColor);
        HexColorInput = normalized;

        foreach (var tile in targets)
        {
            tile.Mode = WallpaperMode.SolidColor;
            tile.SolidColorHex = normalized;
        }

        NotifySelectionModeChanged();
        MarkDirtyAndLivePreview();
        StatusMessage = $"{targets.Count} 台のモニタを単色 {normalized} に設定しました。";
    }

    public void SetOthersSolidBlack()
    {
        var selected = GetSelectedTiles();
        if (selected.Count == 0) return;

        int changed = 0;
        foreach (var tile in MonitorTiles)
        {
            if (!tile.IsSelected)
            {
                tile.Mode = WallpaperMode.SolidColor;
                tile.SolidColorHex = "#000000";
                changed++;
            }
        }

        if (changed > 0)
        {
            MarkDirtyAndLivePreview();
            StatusMessage = $"選択中以外の {changed} 台を単色黒 (#000000) に設定しました。";
        }
    }

    public void SetSelectedUnchanged()
    {
        var targets = GetSelectedTiles();
        if (targets.Count == 0) return;

        foreach (var tile in targets)
        {
            tile.Mode = WallpaperMode.Unchanged;
        }

        NotifySelectionModeChanged();
        HasUnsavedChanges = true;
        StatusMessage = "選択中モニタを「変更なし（管理対象外）」にしました。";
    }

    /// <summary>
    /// 現在の編集内容を全アクティブモニタへ適用し、JSON 保存および復元基準スナップショットを更新します。
    /// </summary>
    public void ApplyAndSave()
    {
        var activeMonitors = MonitorTiles.Select(t => t.Monitor).ToList();
        var mergedRules = CloneRules(_committedRules);

        foreach (var tile in MonitorTiles)
        {
            if (tile.Mode == WallpaperMode.Unchanged)
            {
                mergedRules.Remove(tile.DevicePath);
            }
            else
            {
                mergedRules[tile.DevicePath] = tile.ToRule();
            }
        }

        try
        {
            _wallpaperService.ApplyRulesToActiveMonitors(activeMonitors, mergedRules, _imagePrepService);
            _committedRules = mergedRules;
            _settings.Rules = CloneRules(mergedRules);
            _settingsStore.Save(_settings);
            _committedSnapshot = _wallpaperService.CaptureSnapshot(activeMonitors);
            HasUnsavedChanges = false;
            RebuildOfflineRules(activeMonitors);
            StatusMessage = "壁紙設定を適用して保存しました。モニタ切断・再接続時も自動維持されます。";
        }
        catch (Exception ex)
        {
            StatusMessage = $"適用中にエラーが発生しました: {ex.Message}";
        }
    }

    /// <summary>
    /// 未保存の編集内容と実デスクトップ壁紙を、直前の確定スナップショットへ完全に復元します。
    /// </summary>
    public void CancelAndRevert()
    {
        var activeMonitors = MonitorTiles.Select(t => t.Monitor).ToList();

        if (_committedSnapshot is not null)
        {
            _wallpaperService.RestoreSnapshot(_committedSnapshot, activeMonitors);
        }

        foreach (var tile in MonitorTiles)
        {
            _committedRules.TryGetValue(tile.DevicePath, out var savedRule);
            tile.ApplyFromRule(savedRule);
        }

        NotifySelectionModeChanged();
        HasUnsavedChanges = false;
        StatusMessage = "変更をキャンセルし、直前の壁紙状態に復元しました。";
    }

    public void ReapplySavedRulesToActiveMonitors()
    {
        var activeMonitors = _discoveryService.GetActiveMonitors();
        if (activeMonitors.Count == 0 || _committedRules.Count == 0)
        {
            return;
        }

        _wallpaperService.ApplyRulesToActiveMonitors(activeMonitors, _committedRules, _imagePrepService);
        _committedSnapshot = _wallpaperService.CaptureSnapshot(activeMonitors);
        StatusMessage = $"保存済みルールを現在のアクティブモニタ（{activeMonitors.Count} 台）に再適用しました。";
    }

    /// <summary>
    /// ディスプレイ構成変更やスリープ復帰時に呼び出され、アクティブモニタにのみ保存済みルールを再適用します。
    /// </summary>
    public void OnDisplayConfigurationChanged()
    {
        var activeMonitors = _discoveryService.GetActiveMonitors();
        if (_settings.AutoMaintainEnabled && _committedRules.Count > 0)
        {
            _wallpaperService.ApplyRulesToActiveMonitors(activeMonitors, _committedRules, _imagePrepService);
        }

        if (!HasUnsavedChanges)
        {
            RefreshMonitors();
            StatusMessage = $"ディスプレイ構成変更を検知し、アクティブモニタ（{activeMonitors.Count} 台）へ設定を維持しました。";
        }
    }

    /// <summary>
    /// ブラウザ拡張機能の右クリックメニューから受信した Web 画像をローカル保存し、指定モニタへ即時適用します。
    /// </summary>
    public async Task<ApiActionResult> HandleWebWallpaperRequestAsync(WebWallpaperRequest request)
    {
        try
        {
            string savedImagePath;
            if (!string.IsNullOrWhiteSpace(request.ImageBase64))
            {
                string rawBase64 = request.ImageBase64;
                int commaIdx = rawBase64.IndexOf(',');
                if (commaIdx >= 0)
                {
                    rawBase64 = rawBase64[(commaIdx + 1)..];
                }
                byte[] bytes = Convert.FromBase64String(rawBase64);
                savedImagePath = _imagePrepService.SaveWebImageBytes(bytes, request.ImageUrl);
            }
            else if (!string.IsNullOrWhiteSpace(request.ImageUrl))
            {
                savedImagePath = await _imagePrepService.DownloadWebImageAsync(request.ImageUrl);
            }
            else
            {
                return new ApiActionResult(false, "画像データまたは URL が指定されていません。");
            }

            ApiActionResult result = new(false, "対象モニタが見つかりませんでした。");

            await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
            {
                var activeMonitors = _discoveryService.GetActiveMonitors();
                var target = activeMonitors.FirstOrDefault(m =>
                    string.Equals(m.DevicePath, request.MonitorDevicePath, StringComparison.OrdinalIgnoreCase));

                if (target is null)
                {
                    result = new ApiActionResult(false, "指定されたモニタが現在接続されていません。");
                    return;
                }

                // 適用直前のスナップショットを退避し、Web右クリック設定後でも「元に戻す」できるようにする
                var previousSnapshot = _wallpaperService.CaptureSnapshot(activeMonitors);

                var mergedRules = CloneRules(_committedRules);
                mergedRules[target.DevicePath] = new MonitorWallpaperRule
                {
                    MonitorDevicePath = target.DevicePath,
                    LastKnownName = target.DisplayLabel,
                    LastKnownWidth = target.Bounds.Width,
                    LastKnownHeight = target.Bounds.Height,
                    Mode = WallpaperMode.Image,
                    ImagePath = savedImagePath,
                    SolidColorHex = "#000000",
                    FitMode = ImageFitMode.Fill,
                    UpdatedAtUtc = DateTime.UtcNow
                };

                if (request.SetOthersBlack)
                {
                    foreach (var other in activeMonitors)
                    {
                        if (!string.Equals(other.DevicePath, target.DevicePath, StringComparison.OrdinalIgnoreCase))
                        {
                            mergedRules[other.DevicePath] = new MonitorWallpaperRule
                            {
                                MonitorDevicePath = other.DevicePath,
                                LastKnownName = other.DisplayLabel,
                                LastKnownWidth = other.Bounds.Width,
                                LastKnownHeight = other.Bounds.Height,
                                Mode = WallpaperMode.SolidColor,
                                SolidColorHex = "#000000",
                                FitMode = ImageFitMode.Fill,
                                UpdatedAtUtc = DateTime.UtcNow
                            };
                        }
                    }
                }

                _wallpaperService.ApplyRulesToActiveMonitors(activeMonitors, mergedRules, _imagePrepService);
                _committedRules = mergedRules;
                _settings.Rules = CloneRules(mergedRules);
                _settingsStore.Save(_settings);

                // UI タイルを同期したあと、退避しておいた直前スナップショットを復元基準として維持する
                RefreshMonitors();
                _committedSnapshot = previousSnapshot;
                StatusMessage = $"Web画像を {target.DisplayLabel} に設定しました。（「キャンセル / 元に戻す」で直前に戻せます）";
                result = new ApiActionResult(true, $"{target.DisplayLabel} に壁紙を設定しました。");
            });

            return result;
        }
        catch (Exception ex)
        {
            return new ApiActionResult(false, ex.Message);
        }
    }

    public async Task<ApiActionResult> HandleRevertRequestAsync()
    {
        await System.Windows.Application.Current.Dispatcher.InvokeAsync(CancelAndRevert);
        return new ApiActionResult(true, "直前の壁紙に戻しました。");
    }

    private void RemoveOfflineRule(string? devicePath)
    {
        if (string.IsNullOrWhiteSpace(devicePath)) return;
        _committedRules.Remove(devicePath);
        _settings.Rules.Remove(devicePath);
        _settingsStore.Save(_settings);
        RebuildOfflineRules(MonitorTiles.Select(t => t.Monitor).ToList());
        StatusMessage = "オフラインモニタの保存済みルールを削除しました。";
    }

    private void RebuildOfflineRules(IReadOnlyList<MonitorInfo> activeMonitors)
    {
        OfflineRules.Clear();
        var activeSet = new HashSet<string>(activeMonitors.Select(m => m.DevicePath), StringComparer.OrdinalIgnoreCase);

        foreach (var kv in _committedRules)
        {
            if (!activeSet.Contains(kv.Key))
            {
                string summary = kv.Value.Mode == WallpaperMode.SolidColor
                    ? $"単色 {kv.Value.SolidColorHex}"
                    : $"画像: {Path.GetFileName(kv.Value.ImagePath ?? "")}";

                OfflineRules.Add(new OfflineMonitorRuleItem
                {
                    MonitorDevicePath = kv.Key,
                    DisplayName = string.IsNullOrWhiteSpace(kv.Value.LastKnownName) ? kv.Key : kv.Value.LastKnownName,
                    Summary = summary
                });
            }
        }
    }

    private void MarkDirtyAndLivePreview(MonitorTileViewModel? singleTile = null)
    {
        HasUnsavedChanges = true;
        if (!LivePreviewEnabled) return;

        if (singleTile is not null)
        {
            if (singleTile.Mode != WallpaperMode.Unchanged)
            {
                _wallpaperService.ApplyRuleToMonitor(singleTile.Monitor, singleTile.ToRule(), _imagePrepService);
            }
        }
        else
        {
            ApplyDraftLivePreview();
        }
    }

    private void ApplyDraftLivePreview()
    {
        var activeMonitors = MonitorTiles.Select(t => t.Monitor).ToList();
        var draftRules = new Dictionary<string, MonitorWallpaperRule>(StringComparer.OrdinalIgnoreCase);
        foreach (var tile in MonitorTiles)
        {
            if (tile.Mode != WallpaperMode.Unchanged)
            {
                draftRules[tile.DevicePath] = tile.ToRule();
            }
        }
        _wallpaperService.ApplyRulesToActiveMonitors(activeMonitors, draftRules, _imagePrepService);
    }

    private List<MonitorTileViewModel> GetSelectedTiles()
    {
        var list = MonitorTiles.Where(t => t.IsSelected).ToList();
        if (list.Count == 0 && SelectedTile is not null)
        {
            list.Add(SelectedTile);
        }
        return list;
    }

    private void NotifySelectionModeChanged()
    {
        OnPropertyChanged(nameof(IsSelectedImageMode));
        OnPropertyChanged(nameof(IsSelectedSolidMode));
        OnPropertyChanged(nameof(IsSelectedUnchangedMode));
        OnPropertyChanged(nameof(SelectedFitMode));
        OnPropertyChanged(nameof(SelectedCountLabel));
    }

    private static Dictionary<string, MonitorWallpaperRule> CloneRules(Dictionary<string, MonitorWallpaperRule> source)
    {
        var copy = new Dictionary<string, MonitorWallpaperRule>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in source)
        {
            copy[kv.Key] = kv.Value.Clone();
        }
        return copy;
    }
}
