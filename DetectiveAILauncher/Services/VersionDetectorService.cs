using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DetectiveAILauncher.Services;

/// <summary>
/// Detects installed versions of Python, Ollama, Open WebUI, Caddy and fetches latest versions from online sources.
/// </summary>
public class VersionDetectorService
{
    private readonly AppSettings _settings;
    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(10) };

    public record VersionResult(string Component, string? Installed, string? Latest, string Status);

    public VersionDetectorService(AppSettings settings)
    {
        _settings = settings;
    }

    public async Task<IReadOnlyList<VersionResult>> DetectAllAsync(CancellationToken ct = default)
    {
        var results = new List<VersionResult>();

        var pythonInstalled = GetPythonVersion();
        var ollamaInstalled = GetOllamaVersion();
        var webuiInstalled = GetWebUIVersion();
        var caddyInstalled = GetCaddyVersion();

        var latestTasks = new[]
        {
            GetLatestPythonAsync(ct),
            GetLatestOllamaAsync(ct),
            GetLatestWebUIAsync(ct),
            GetLatestCaddyAsync(ct)
        };
        var latest = await Task.WhenAll(latestTasks);

        results.Add(ToResult("Python", pythonInstalled, latest[0]));
        results.Add(ToResult("Ollama", ollamaInstalled, latest[1]));
        results.Add(ToResult("Open WebUI", webuiInstalled, latest[2]));
        results.Add(ToResult("Caddy", caddyInstalled, latest[3]));

        return results;
    }

    private static VersionResult ToResult(string component, string? installed, string? latest)
    {
        var status = installed == null
            ? "Not installed"
            : latest == null
                ? "Installed (update check unavailable)"
                : IsNewer(latest, installed)
                    ? "Update available"
                    : "Up to date";
        return new VersionResult(component, installed ?? "—", latest ?? "—", status);
    }

    private static bool IsNewer(string available, string installed)
    {
        try
        {
            var a = NormalizeVersion(available);
            var i = NormalizeVersion(installed);
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(i)) return false;
            var aParts = a.Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
            var iParts = i.Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
            for (int j = 0; j < Math.Max(aParts.Length, iParts.Length); j++)
            {
                var av = j < aParts.Length ? aParts[j] : 0;
                var iv = j < iParts.Length ? iParts[j] : 0;
                if (av > iv) return true;
                if (av < iv) return false;
            }
            return false;
        }
        catch { return false; }
    }

    private static string? NormalizeVersion(string v)
    {
        if (string.IsNullOrWhiteSpace(v)) return null;
        var m = Regex.Match(v, @"(\d+(?:\.\d+)*(?:\.\d+)?)");
        return m.Success ? m.Groups[1].Value.Trim() : v.Trim();
    }

    private static string? GetPythonVersion()
    {
        var exe = InstallerService.FindPythonExe();
        if (string.IsNullOrEmpty(exe)) return null;
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--version",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (p == null) return null;
            p.WaitForExit(5000);
            var outStr = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            var m = Regex.Match(outStr, @"Python\s+(\d+\.\d+\.\d+)");
            return m.Success ? m.Groups[1].Value : null;
        }
        catch { return null; }
    }

    private static string? GetOllamaVersion()
    {
        var exe = InstallerService.FindOllamaExe();
        if (string.IsNullOrEmpty(exe)) return null;
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--version",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (p == null) return null;
            p.WaitForExit(5000);
            var outStr = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            var m = Regex.Match(outStr, @"(\d+\.\d+\.\d+)");
            return m.Success ? m.Groups[1].Value : null;
        }
        catch { return null; }
    }

    private string? GetWebUIVersion()
    {
        var pipExe = Path.Combine(_settings.WebUIVenv, "Scripts", "python.exe");
        if (!File.Exists(pipExe)) return null;
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = pipExe,
                Arguments = "-m pip show open-webui",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (p == null) return null;
            p.WaitForExit(5000);
            var outStr = p.StandardOutput.ReadToEnd();
            var m = Regex.Match(outStr, @"Version:\s*(\S+)");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }
        catch { return null; }
    }

    private string? GetCaddyVersion()
    {
        var exe = _settings.CaddyExe;
        if (!File.Exists(exe)) return null;
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "version",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (p == null) return null;
            p.WaitForExit(5000);
            var outStr = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            var m = Regex.Match(outStr, @"v(\d+\.\d+\.\d+)");
            return m.Success ? m.Groups[1].Value : null;
        }
        catch { return null; }
    }

    private static async Task<string?> GetLatestPythonAsync(CancellationToken ct)
    {
        try
        {
            var json = await HttpClient.GetStringAsync("https://api.github.com/repos/python/cpython/tags?per_page=100", ct);
            using var doc = JsonDocument.Parse(json);
            string? latest = null;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var name = el.GetProperty("name").GetString() ?? "";
                var m = Regex.Match(name, @"^v?(3\.11\.\d+)$");
                if (m.Success && (latest == null || IsNewer(m.Groups[1].Value, latest)))
                    latest = m.Groups[1].Value;
            }
            return latest;
        }
        catch { }
        return null;
    }

    private static async Task<string?> GetLatestOllamaAsync(CancellationToken ct)
    {
        try
        {
            var json = await HttpClient.GetStringAsync("https://api.github.com/repos/ollama/ollama/releases/latest", ct);
            using var doc = JsonDocument.Parse(json);
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            var m = Regex.Match(tag, @"v?(\d+\.\d+\.\d+)");
            return m.Success ? m.Groups[1].Value : null;
        }
        catch { }
        return null;
    }

    private static async Task<string?> GetLatestWebUIAsync(CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://pypi.org/pypi/open-webui/json");
            req.Headers.TryAddWithoutValidation("User-Agent", "DetectiveAILauncher/1.0");
            using var res = await HttpClient.SendAsync(req, ct);
            res.EnsureSuccessStatusCode();
            var json = await res.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            var version = doc.RootElement.GetProperty("info").GetProperty("version").GetString();
            return version;
        }
        catch { }
        return null;
    }

    private static async Task<string?> GetLatestCaddyAsync(CancellationToken ct)
    {
        try
        {
            var json = await HttpClient.GetStringAsync("https://api.github.com/repos/caddyserver/caddy/releases/latest", ct);
            using var doc = JsonDocument.Parse(json);
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            var m = Regex.Match(tag, @"v?(\d+\.\d+\.\d+)");
            return m.Success ? m.Groups[1].Value : null;
        }
        catch { }
        return null;
    }
}
