using Microsoft.Win32;

namespace MultiMonitorWallpaper.Services;

/// <summary>
/// 管理者権限不要の HKCU レジストリを用いて、エクスプローラーの画像ファイル右クリックメニューへ
/// 本アプリを登録・解除するサービスです。
/// </summary>
public sealed class ExplorerContextMenuService
{
    private const string BaseKeyPath = @"Software\Classes\SystemFileAssociations\image\shell\MultiMonitorWallpaper";

    public bool IsRegistered()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(BaseKeyPath, writable: false);
            return key is not null;
        }
        catch
        {
            return false;
        }
    }

    public void Register()
    {
        string exePath = Environment.ProcessPath ?? string.Empty;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return;
        }

        using var root = Registry.CurrentUser.CreateSubKey(BaseKeyPath);
        root.SetValue("", "マルチモニタ壁紙アプリで設定...");
        root.SetValue("Icon", $"\"{exePath}\",0");

        using var command = root.CreateSubKey("command");
        command.SetValue("", $"\"{exePath}\" --open-image \"%1\"");
    }

    public void Unregister()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(BaseKeyPath, throwOnMissingSubKey: false);
        }
        catch
        {
            // 解除時の例外は無視する
        }
    }
}
