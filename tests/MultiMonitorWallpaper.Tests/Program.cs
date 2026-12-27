using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using MultiMonitorWallpaper.Models;
using MultiMonitorWallpaper.Services;

int passed = 0;
int failed = 0;

void RunTest(string name, Action test)
{
    try
    {
        test();
        Console.WriteLine($"[PASS] {name}");
        passed++;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        failed++;
    }
}

async Task RunAsyncTest(string name, Func<Task> test)
{
    try
    {
        await test();
        Console.WriteLine($"[PASS] {name}");
        passed++;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        failed++;
    }
}

void Assert(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

string tempRoot = Path.Combine(Path.GetTempPath(), "MMW_Tests_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tempRoot);

try
{
    RunTest("NormalizeHexColor handles short, lowercase, missing # and invalid values", () =>
    {
        Assert(ImagePreparationService.NormalizeHexColor("000") == "#000000", "Short hex failed");
        Assert(ImagePreparationService.NormalizeHexColor("#1a2b3c") == "#1A2B3C", "Lowercase hex failed");
        Assert(ImagePreparationService.NormalizeHexColor("ff00aa") == "#FF00AA", "Missing # failed");
        Assert(ImagePreparationService.NormalizeHexColor("invalid") == "#000000", "Invalid fallback failed");
    });

    RunTest("EnsureSolidColorImage generates exact color PNG and reuses cache", () =>
    {
        var prep = new ImagePreparationService(
            Path.Combine(tempRoot, "solid"),
            Path.Combine(tempRoot, "fitted"),
            Path.Combine(tempRoot, "web"));

        string path1 = prep.EnsureSolidColorImage("#000000");
        string path2 = prep.EnsureSolidColorImage("000");
        Assert(path1 == path2, "Cache path mismatch");
        Assert(File.Exists(path1), "Solid image not created");

        using var bmp = new Bitmap(path1);
        var px = bmp.GetPixel(10, 10);
        Assert(px.R == 0 && px.G == 0 && px.B == 0, $"Expected black pixel, got {px}");

        string redPath = prep.EnsureSolidColorImage("#FF2233");
        using var redBmp = new Bitmap(redPath);
        var rpx = redBmp.GetPixel(5, 5);
        Assert(rpx.R == 0xFF && rpx.G == 0x22 && rpx.B == 0x33, $"Expected #FF2233, got {rpx}");
    });

    RunTest("PrepareMonitorImage renders target resolution for all ImageFitModes", () =>
    {
        var prep = new ImagePreparationService(
            Path.Combine(tempRoot, "solid2"),
            Path.Combine(tempRoot, "fitted2"),
            Path.Combine(tempRoot, "web2"));

        string srcPath = Path.Combine(tempRoot, "sample.png");
        using (var src = new Bitmap(400, 200))
        using (var g = Graphics.FromImage(src))
        {
            g.Clear(Color.CornflowerBlue);
            src.Save(srcPath, ImageFormat.Png);
        }

        foreach (var mode in Enum.GetValues<ImageFitMode>())
        {
            string outPath = prep.PrepareMonitorImage(srcPath, 1280, 720, mode, "#000000");
            Assert(File.Exists(outPath), $"Output missing for {mode}");
            using var outBmp = new Bitmap(outPath);
            Assert(outBmp.Width == 1280 && outBmp.Height == 720, $"Wrong dimensions for {mode}");
        }
    });

    RunTest("SaveWebImageBytes validates and stores PNG", () =>
    {
        var prep = new ImagePreparationService(
            Path.Combine(tempRoot, "solid3"),
            Path.Combine(tempRoot, "fitted3"),
            Path.Combine(tempRoot, "web3"));

        using var ms = new MemoryStream();
        using (var bmp = new Bitmap(120, 80))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.MediumSeaGreen);
            bmp.Save(ms, ImageFormat.Png);
        }

        string saved = prep.SaveWebImageBytes(ms.ToArray(), "https://example.com/test.png");
        Assert(File.Exists(saved), "Web image not saved");
        using var loaded = new Bitmap(saved);
        Assert(loaded.Width == 120 && loaded.Height == 80, "Loaded web image dimensions mismatch");
    });

    RunTest("SettingsStore persists rules case-insensitively including offline monitors", () =>
    {
        string settingsPath = Path.Combine(tempRoot, "settings.json");
        var store = new SettingsStore(settingsPath);
        var settings = new AppSettings
        {
            LivePreviewEnabled = true,
            AutoMaintainEnabled = true,
            LocalApiPort = 48765
        };
        settings.Rules[@"\\?\DISPLAY#DELA123#1"] = new MonitorWallpaperRule
        {
            MonitorDevicePath = @"\\?\DISPLAY#DELA123#1",
            LastKnownName = "#1 DELL",
            Mode = WallpaperMode.SolidColor,
            SolidColorHex = "#000000"
        };
        settings.Rules[@"\\?\DISPLAY#BENQ999#3"] = new MonitorWallpaperRule
        {
            MonitorDevicePath = @"\\?\DISPLAY#BENQ999#3",
            LastKnownName = "#3 BenQ",
            Mode = WallpaperMode.Image,
            ImagePath = @"C:\wallpapers\hero.png"
        };

        store.Save(settings);
        var reloaded = store.Load();

        Assert(reloaded.Rules.Count == 2, "Expected 2 rules");
        Assert(reloaded.Rules.TryGetValue(@"\\?\display#dela123#1", out var r1), "Case-insensitive lookup failed");
        Assert(r1!.Mode == WallpaperMode.SolidColor && r1.SolidColorHex == "#000000", "Rule 1 mismatch");
        Assert(reloaded.Rules.TryGetValue(@"\\?\DISPLAY#BENQ999#3", out var r3), "Rule 3 missing");
        Assert(r3!.ImagePath == @"C:\wallpapers\hero.png", "Rule 3 path mismatch");
    });

    RunTest("MonitorLayoutCalculator scales negative-coordinate multi-monitor setup within canvas", () =>
    {
        var monitors = new List<MonitorInfo>
        {
            new() { DevicePath = "M1", DisplayIndex = 1, Bounds = new IntRect(-1920, 0, 0, 1080), IsPrimary = false },
            new() { DevicePath = "M2", DisplayIndex = 2, Bounds = new IntRect(0, 0, 2560, 1440), IsPrimary = true },
            new() { DevicePath = "M3", DisplayIndex = 3, Bounds = new IntRect(2560, -200, 3640, 1720), IsPrimary = false }
        };

        var layouts = MonitorLayoutCalculator.Calculate(monitors, 800, 400, padding: 20);
        Assert(layouts.Count == 3, "Expected 3 layouts");
        foreach (var l in layouts)
        {
            Assert(l.Left >= 19.9 && l.Top >= 19.9, $"Out of top-left bounds: {l}");
            Assert(l.Left + l.Width <= 780.1 && l.Top + l.Height <= 380.1, $"Out of bottom-right bounds: {l}");
        }
        Assert(layouts[0].Left < layouts[1].Left && layouts[1].Left < layouts[2].Left, "Horizontal order broken");
    });

    await RunAsyncTest("LocalApiServerService responds to /api/health and /api/monitors", async () =>
    {
        using var server = new LocalApiServerService();
        server.GetMonitorsHandler = () => new List<MonitorInfo>
        {
            new()
            {
                DevicePath = @"\\?\DISPLAY#TEST#1",
                DisplayIndex = 1,
                FriendlyName = "Test Monitor",
                Bounds = new IntRect(0, 0, 1920, 1080),
                IsPrimary = true
            }
        };

        int testPort = 48799;
        Assert(server.Start(testPort), "Server failed to start");

        using var http = new HttpClient();
        string healthJson = await http.GetStringAsync($"http://127.0.0.1:{testPort}/api/health");
        Assert(healthJson.Contains("\"ok\":true"), $"Unexpected health response: {healthJson}");

        string monitorsJson = await http.GetStringAsync($"http://127.0.0.1:{testPort}/api/monitors");
        using var doc = JsonDocument.Parse(monitorsJson);
        var arr = doc.RootElement.GetProperty("monitors");
        Assert(arr.GetArrayLength() == 1, "Expected 1 monitor");
        Assert(arr[0].GetProperty("friendlyName").GetString() == "Test Monitor", "FriendlyName mismatch");
    });
}
finally
{
    try { Directory.Delete(tempRoot, recursive: true); } catch { }
}

Console.WriteLine($"Summary: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;
