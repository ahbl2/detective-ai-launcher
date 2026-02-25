using System.IO;
using System.Text.Json;
using System.Windows;

namespace DetectiveAILauncher.Services;

public class AppSettings
{
    public string BaseDir { get; set; } = @"C:\Services";
    public int WebUIPort { get; set; } = 8080;
    public int HttpsPort { get; set; } = 443;
    public string? OverrideLanIp { get; set; }
    public bool RunAtLogin { get; set; }
    public bool StartMinimizedToTray { get; set; } = true;
    /// <summary>When true, automatically restart Ollama/WebUI/Caddy if they crash (exited unexpectedly). Cooldown 60s between restarts per component.</summary>
    public bool AutoRestartCrashedComponents { get; set; }

    private static string SettingsPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DetectiveAILauncher",
            "settings.json");

    public static AppSettings Load()
    {
        try
        {
            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public string CaddyDir => Path.Combine(BaseDir, "caddy");
    public string CaddyExe => Path.Combine(CaddyDir, "caddy.exe");
    public string CaddyfilePath => Path.Combine(CaddyDir, "Caddyfile");
    public string CaddyDataDir => Path.Combine(CaddyDir, "data");
    public string WebUIDir => Path.Combine(BaseDir, "webui");
    public string WebUIVenv => Path.Combine(WebUIDir, "venv");
    public string WebUIDataDir => Path.Combine(WebUIDir, "data");
    public string LogsDir => Path.Combine(BaseDir, "logs");
    public string DownloadsDir => Path.Combine(BaseDir, "downloads");
}
