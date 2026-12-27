using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using MultiMonitorWallpaper.Models;

namespace MultiMonitorWallpaper.Services;

/// <summary>
/// 単色 PNG 生成、モニタ別フィット画像のキャッシュ作成、Web 画像のダウンロード・保存を担当するサービスです。
/// </summary>
public sealed class ImagePreparationService
{
    private static readonly HttpClient SharedHttpClient = CreateHttpClient();

    private readonly string _solidCacheDir;
    private readonly string _fittedCacheDir;
    private readonly string _webImagesDir;

    public ImagePreparationService(
        string? solidCacheDir = null,
        string? fittedCacheDir = null,
        string? webImagesDir = null)
    {
        _solidCacheDir = solidCacheDir ?? AppPaths.SolidCacheDir;
        _fittedCacheDir = fittedCacheDir ?? AppPaths.FittedCacheDir;
        _webImagesDir = webImagesDir ?? AppPaths.WebImagesDir;

        Directory.CreateDirectory(_solidCacheDir);
        Directory.CreateDirectory(_fittedCacheDir);
        Directory.CreateDirectory(_webImagesDir);
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) MultiMonitorWallpaper/1.0");
        return client;
    }

    /// <summary>
    /// HEX カラー文字列を #RRGGBB 形式（大文字）に正規化します。不正値の場合は黒 (#000000) を返します。
    /// </summary>
    public static string NormalizeHexColor(string? hexColor)
    {
        if (string.IsNullOrWhiteSpace(hexColor))
        {
            return "#000000";
        }

        string trimmed = hexColor.Trim();
        if (!trimmed.StartsWith('#'))
        {
            trimmed = "#" + trimmed;
        }

        if (trimmed.Length == 4)
        {
            // 短縮記法 #RGB を #RRGGBB に展開
            trimmed = $"#{trimmed[1]}{trimmed[1]}{trimmed[2]}{trimmed[2]}{trimmed[3]}{trimmed[3]}";
        }

        if (trimmed.Length == 7 && int.TryParse(trimmed[1..], System.Globalization.NumberStyles.HexNumber, null, out _))
        {
            return trimmed.ToUpperInvariant();
        }

        return "#000000";
    }

    public static Color ParseDrawingColor(string? hexColor)
    {
        string normalized = NormalizeHexColor(hexColor);
        return ColorTranslator.FromHtml(normalized);
    }

    /// <summary>
    /// 指定された単色の PNG 画像をキャッシュから取得（未作成なら 64x64 で生成）してパスを返します。
    /// </summary>
    public string EnsureSolidColorImage(string? hexColor)
    {
        string normalized = NormalizeHexColor(hexColor);
        string fileName = $"solid_{normalized[1..]}.png";
        string path = Path.Combine(_solidCacheDir, fileName);

        if (File.Exists(path) && new FileInfo(path).Length > 0)
        {
            return path;
        }

        Color color = ParseDrawingColor(normalized);
        using var bmp = new Bitmap(64, 64, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(color);
        }

        string tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bmp.Save(tempPath, ImageFormat.Png);
        File.Move(tempPath, path, overwrite: true);
        return path;
    }

    /// <summary>
    /// 指定モニタの解像度とフィット方式に合わせてレンダリングした PNG 画像をキャッシュ生成して返します。
    /// Windows 標準の Position 設定が全モニタ共通である制限を回避し、モニタ別フィットと WebP 等の変換を実現します。
    /// </summary>
    public string PrepareMonitorImage(
        string sourceImagePath,
        int targetWidth,
        int targetHeight,
        ImageFitMode fitMode,
        string? backgroundHex = "#000000")
    {
        if (!File.Exists(sourceImagePath))
        {
            throw new FileNotFoundException("壁紙画像ファイルが見つかりません。", sourceImagePath);
        }

        if (targetWidth <= 0 || targetHeight <= 0)
        {
            targetWidth = 1920;
            targetHeight = 1080;
        }

        string normalizedBg = NormalizeHexColor(backgroundHex);
        var info = new FileInfo(sourceImagePath);
        string keySource = $"{sourceImagePath.ToLowerInvariant()}|{info.LastWriteTimeUtc.Ticks}|{info.Length}|{targetWidth}x{targetHeight}|{fitMode}|{normalizedBg}";
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(keySource)))[..24].ToLowerInvariant();
        string outputPath = Path.Combine(_fittedCacheDir, $"fit_{hash}.png");

        if (File.Exists(outputPath) && new FileInfo(outputPath).Length > 0)
        {
            return outputPath;
        }

        using Bitmap sourceBmp = LoadBitmapAnyFormat(sourceImagePath);
        using var canvas = new Bitmap(targetWidth, targetHeight, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(canvas))
        {
            g.Clear(ParseDrawingColor(normalizedBg));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;

            switch (fitMode)
            {
                case ImageFitMode.Stretch:
                    g.DrawImage(sourceBmp, new Rectangle(0, 0, targetWidth, targetHeight));
                    break;

                case ImageFitMode.Center:
                {
                    int x = (targetWidth - sourceBmp.Width) / 2;
                    int y = (targetHeight - sourceBmp.Height) / 2;
                    g.DrawImage(sourceBmp, new Rectangle(x, y, sourceBmp.Width, sourceBmp.Height));
                    break;
                }

                case ImageFitMode.Tile:
                {
                    using var brush = new TextureBrush(sourceBmp, WrapMode.Tile);
                    g.FillRectangle(brush, new Rectangle(0, 0, targetWidth, targetHeight));
                    break;
                }

                case ImageFitMode.Fit:
                {
                    double scale = Math.Min((double)targetWidth / sourceBmp.Width, (double)targetHeight / sourceBmp.Height);
                    int drawW = Math.Max(1, (int)Math.Round(sourceBmp.Width * scale));
                    int drawH = Math.Max(1, (int)Math.Round(sourceBmp.Height * scale));
                    int x = (targetWidth - drawW) / 2;
                    int y = (targetHeight - drawH) / 2;
                    g.DrawImage(sourceBmp, new Rectangle(x, y, drawW, drawH));
                    break;
                }

                case ImageFitMode.Fill:
                default:
                {
                    double scale = Math.Max((double)targetWidth / sourceBmp.Width, (double)targetHeight / sourceBmp.Height);
                    int drawW = Math.Max(1, (int)Math.Round(sourceBmp.Width * scale));
                    int drawH = Math.Max(1, (int)Math.Round(sourceBmp.Height * scale));
                    int x = (targetWidth - drawW) / 2;
                    int y = (targetHeight - drawH) / 2;
                    g.DrawImage(sourceBmp, new Rectangle(x, y, drawW, drawH));
                    break;
                }
            }
        }

        string tempPath = outputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        canvas.Save(tempPath, ImageFormat.Png);
        File.Move(tempPath, outputPath, overwrite: true);
        return outputPath;
    }

    /// <summary>
    /// ブラウザ拡張等から受け取った画像バイト列を検証・PNG 変換して永続保存します。
    /// </summary>
    public string SaveWebImageBytes(byte[] imageBytes, string? sourceHint = null)
    {
        if (imageBytes == null || imageBytes.Length == 0)
        {
            throw new ArgumentException("画像データが空です。", nameof(imageBytes));
        }

        // Windows IDesktopWallpaper で確実に適用できるよう PNG に正規化して保存する
        using var ms = new MemoryStream(imageBytes);
        using Bitmap bmp = LoadBitmapFromStream(ms);

        string hash = Convert.ToHexString(SHA256.HashData(imageBytes))[..16].ToLowerInvariant();
        string fileName = $"web_{DateTime.Now:yyyyMMdd_HHmmss}_{hash}.png";
        string outputPath = Path.Combine(_webImagesDir, fileName);

        string tempPath = outputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bmp.Save(tempPath, ImageFormat.Png);
        File.Move(tempPath, outputPath, overwrite: true);
        return outputPath;
    }

    /// <summary>
    /// 指定された http/https URL から画像をダウンロードしてローカルに保存します。
    /// </summary>
    public async Task<string> DownloadWebImageAsync(string url, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("有効な http/https 画像 URL ではありません。", nameof(url));
        }

        byte[] bytes = await SharedHttpClient.GetByteArrayAsync(uri, cancellationToken);
        return SaveWebImageBytes(bytes, url);
    }

    private static Bitmap LoadBitmapAnyFormat(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return LoadBitmapFromStream(fs);
        }
        catch
        {
            // System.Drawing で読めない形式（WebP 等）は WPF の WIC デコーダにフォールバックする
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return DecodeViaWicToBitmap(fs);
        }
    }

    private static Bitmap LoadBitmapFromStream(Stream stream)
    {
        long startPos = stream.CanSeek ? stream.Position : 0;
        try
        {
            using var loaded = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
            return new Bitmap(loaded);
        }
        catch
        {
            if (stream.CanSeek)
            {
                stream.Position = startPos;
                return DecodeViaWicToBitmap(stream);
            }
            throw;
        }
    }

    private static Bitmap DecodeViaWicToBitmap(Stream stream)
    {
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(frame));
        using var pngStream = new MemoryStream();
        encoder.Save(pngStream);
        pngStream.Position = 0;
        using var img = Image.FromStream(pngStream);
        return new Bitmap(img);
    }
}
