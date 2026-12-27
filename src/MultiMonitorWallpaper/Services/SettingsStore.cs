using System.IO;
using System.Text.Json;
using MultiMonitorWallpaper.Models;

namespace MultiMonitorWallpaper.Services;

/// <summary>
/// アプリ設定およびモニタ別ルールを JSON ファイルへ読み書きするストアです。
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _settingsFilePath;

    public SettingsStore(string? settingsFilePath = null)
    {
        _settingsFilePath = settingsFilePath ?? AppPaths.SettingsFilePath;
    }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_settingsFilePath))
            {
                return new AppSettings();
            }

            string json = File.ReadAllText(_settingsFilePath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (loaded is null)
            {
                return new AppSettings();
            }

            // デバイスパス照合で大文字・小文字を区別しない辞書に正規化する
            var normalizedRules = new Dictionary<string, MonitorWallpaperRule>(StringComparer.OrdinalIgnoreCase);
            if (loaded.Rules is not null)
            {
                foreach (var kv in loaded.Rules)
                {
                    normalizedRules[kv.Key] = kv.Value;
                }
            }
            loaded.Rules = normalizedRules;
            return loaded;
        }
        catch
        {
            return new AppSettings();
        }
    }

    /// <summary>
    /// 一時ファイル経由のアトミックな置き換えで設定 JSON を安全に保存します。
    /// </summary>
    public void Save(AppSettings settings)
    {
        string? dir = Path.GetDirectoryName(_settingsFilePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string json = JsonSerializer.Serialize(settings, JsonOptions);
        string tempPath = _settingsFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, _settingsFilePath, overwrite: true);
    }
}
