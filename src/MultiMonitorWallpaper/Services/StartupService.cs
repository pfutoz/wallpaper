using Microsoft.Win32;

namespace MultiMonitorWallpaper.Services;

/// <summary>
/// 現在のユーザーのレジストリ（HKCU\...\Run）へ Windows スタートアップ登録・解除を行うサービスです。
/// </summary>
public sealed class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "MultiMonitorWallpaper";

    public bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch
        {
            return false;
        }
    }

    public void SetEnabled(bool enabled, bool startMinimized = true)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);

        if (enabled)
        {
            string exePath = Environment.ProcessPath ?? string.Empty;
            if (string.IsNullOrWhiteSpace(exePath))
            {
                return;
            }

            string cmd = startMinimized ? $"\"{exePath}\" --minimized" : $"\"{exePath}\"";
            key.SetValue(ValueName, cmd, RegistryValueKind.String);
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
