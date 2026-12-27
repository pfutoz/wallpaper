using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using MultiMonitorWallpaper.Models;

namespace MultiMonitorWallpaper.Services;

/// <summary>
/// ブラウザ拡張機能から受け取る壁紙設定リクエストのペイロードです。
/// </summary>
public sealed record WebWallpaperRequest(
    string? MonitorDevicePath,
    string? ImageBase64,
    string? ImageUrl,
    bool SetOthersBlack);

public sealed record ApiActionResult(bool Ok, string Message);

/// <summary>
/// ブラウザ拡張機能と連携するためのローカルホスト限定（127.0.0.1）HTTP API サーバーです。
/// モニタ一覧取得（/api/monitors）、画像設定（/api/set-wallpaper）、直前に戻す（/api/revert）を提供します。
/// </summary>
public sealed class LocalApiServerService : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _listenTask;

    public Func<IReadOnlyList<MonitorInfo>>? GetMonitorsHandler { get; set; }
    public Func<WebWallpaperRequest, Task<ApiActionResult>>? SetWallpaperHandler { get; set; }
    public Func<Task<ApiActionResult>>? RevertHandler { get; set; }

    public int Port { get; private set; }
    public bool IsRunning => _listener?.IsListening == true;

    /// <summary>
    /// 指定ポートでローカル HTTP API サーバーを起動します。
    /// </summary>
    public bool Start(int port)
    {
        Stop();
        Port = port;

        try
        {
            var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Start();

            _listener = listener;
            _cts = new CancellationTokenSource();
            _listenTask = Task.Run(() => ListenLoopAsync(listener, _cts.Token));
            return true;
        }
        catch
        {
            Stop();
            return false;
        }
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        try { _listener?.Close(); } catch { }
        _listener = null;
        _cts?.Dispose();
        _cts = null;
        _listenTask = null;
    }

    private async Task ListenLoopAsync(HttpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            _ = Task.Run(() => HandleRequestAsync(context), ct);
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext context)
    {
        var req = context.Request;
        var res = context.Response;

        res.Headers["Access-Control-Allow-Origin"] = "*";
        res.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
        res.Headers["Access-Control-Allow-Headers"] = "Content-Type";

        if (string.Equals(req.HttpMethod, "OPTIONS", StringComparison.OrdinalIgnoreCase))
        {
            res.StatusCode = 204;
            res.Close();
            return;
        }

        try
        {
            string path = req.Url?.AbsolutePath.TrimEnd('/') ?? string.Empty;

            if (req.HttpMethod == "GET" && path == "/api/health")
            {
                await WriteJsonAsync(res, 200, new { ok = true, app = "MultiMonitorWallpaper", port = Port });
                return;
            }

            if (req.HttpMethod == "GET" && path == "/api/monitors")
            {
                var monitors = GetMonitorsHandler?.Invoke() ?? Array.Empty<MonitorInfo>();
                var dto = monitors.Select(m => new
                {
                    devicePath = m.DevicePath,
                    displayIndex = m.DisplayIndex,
                    friendlyName = m.FriendlyName,
                    displayLabel = m.DisplayLabel,
                    width = m.Bounds.Width,
                    height = m.Bounds.Height,
                    isPrimary = m.IsPrimary
                });
                await WriteJsonAsync(res, 200, new { ok = true, monitors = dto });
                return;
            }

            if (req.HttpMethod == "POST" && path == "/api/set-wallpaper")
            {
                using var reader = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8);
                string body = await reader.ReadToEndAsync();
                var payload = JsonSerializer.Deserialize<WebWallpaperRequest>(body, JsonOptions);

                if (payload is null || string.IsNullOrWhiteSpace(payload.MonitorDevicePath))
                {
                    await WriteJsonAsync(res, 400, new { ok = false, message = "monitorDevicePath is required." });
                    return;
                }

                if (SetWallpaperHandler is null)
                {
                    await WriteJsonAsync(res, 503, new { ok = false, message = "Handler not ready." });
                    return;
                }

                var result = await SetWallpaperHandler(payload);
                await WriteJsonAsync(res, result.Ok ? 200 : 400, new { ok = result.Ok, message = result.Message });
                return;
            }

            if (req.HttpMethod == "POST" && path == "/api/revert")
            {
                if (RevertHandler is null)
                {
                    await WriteJsonAsync(res, 503, new { ok = false, message = "Handler not ready." });
                    return;
                }

                var result = await RevertHandler();
                await WriteJsonAsync(res, result.Ok ? 200 : 400, new { ok = result.Ok, message = result.Message });
                return;
            }

            await WriteJsonAsync(res, 404, new { ok = false, message = "Not found" });
        }
        catch (Exception ex)
        {
            try
            {
                await WriteJsonAsync(res, 500, new { ok = false, message = ex.Message });
            }
            catch { }
        }
    }

    private static async Task WriteJsonAsync(HttpListenerResponse response, int statusCode, object payload)
    {
        response.StatusCode = statusCode;
        response.ContentType = "application/json; charset=utf-8";
        byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, JsonOptions));
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes);
        response.Close();
    }

    public void Dispose()
    {
        Stop();
    }
}
