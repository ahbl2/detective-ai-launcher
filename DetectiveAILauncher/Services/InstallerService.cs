using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace DetectiveAILauncher.Services;

public class InstallerService
{
    private readonly AppSettings _settings;
    private readonly LogService _log;
    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromMinutes(15) };

    public const string PythonTargetDir = @"C:\Python311";

    public InstallerService(AppSettings settings, LogService log)
    {
        _settings = settings;
        _log = log;
    }

    public void EnsureDirectories()
    {
        _log.LogApp("Creating directories under " + _settings.BaseDir);
        var dirs = new[]
        {
            _settings.BaseDir,
            _settings.CaddyDir,
            _settings.CaddyDataDir,
            Path.Combine(_settings.BaseDir, "webui"),
            _settings.WebUIDataDir,
            _settings.LogsDir,
            _settings.DownloadsDir
        };
        foreach (var d in dirs)
        {
            try
            {
                Directory.CreateDirectory(d);
                _log.LogApp("  Created: " + d);
            }
            catch (Exception ex)
            {
                _log.LogApp("  Failed to create " + d + ": " + ex.Message, true);
            }
        }
    }

    public async Task<bool> InstallPythonAsync(IProgress<string>? progress, CancellationToken ct)
    {
        progress?.Report("Checking Python 3.11...");
        var pythonExe = FindPythonExe();
        if (!string.IsNullOrEmpty(pythonExe))
        {
            _log.LogApp("Python already installed at " + pythonExe);
            progress?.Report("Python already installed.");
            return true;
        }

        var entry = DownloadManifest.Python;
        progress?.Report("Downloading Python installer...");
        _log.LogApp("Downloading Python " + entry.Version + " from " + entry.Url);
        var dest = Path.Combine(_settings.DownloadsDir, $"python-{entry.Version}-amd64.exe");
        if (!await DownloadFileWithRetryAsync(entry.Url, dest, "Python", progress, ct))
            return false;

        if (!VerifyDownloadSha256(dest, entry.ExpectedSha256, "Python", progress))
            return false;

        progress?.Report("Installing Python (silent)...");
        if (!await RunPythonInstallerWithRetryAsync(dest, progress, ct))
            return false;

        pythonExe = FindPythonExe();
        if (!string.IsNullOrEmpty(pythonExe))
        {
            _log.LogApp("Python installed successfully at " + pythonExe);
            progress?.Report("Python installed.");
            return true;
        }
        _log.LogApp("Python executable not found after install. Check " + PythonTargetDir + " or install Python 3.11 manually.", true);
        progress?.Report("Install may have failed. Verify " + PythonTargetDir);
        return false;
    }

    public async Task<bool> InstallOllamaAsync(IProgress<string>? progress, CancellationToken ct)
    {
        progress?.Report("Checking Ollama...");
        var ollamaExe = FindOllamaExe();
        if (!string.IsNullOrEmpty(ollamaExe))
        {
            _log.LogApp("Ollama already found: " + ollamaExe);
            progress?.Report("Ollama already installed.");
            return true;
        }

        var ollamaEntry = DownloadManifest.Ollama;
        progress?.Report("Downloading Ollama installer...");
        _log.LogApp("Downloading Ollama from " + ollamaEntry.Url);
        var dest = Path.Combine(_settings.DownloadsDir, "OllamaSetup.exe");
        if (!await DownloadFileWithRetryAsync(ollamaEntry.Url, dest, "Ollama", progress, ct))
            return false;

        if (!VerifyDownloadSha256(dest, ollamaEntry.ExpectedSha256, "Ollama", progress))
            return false;

        progress?.Report("Installing Ollama (silent)...");
        if (!await RunOllamaInstallerWithRetryAsync(dest, progress, ct))
            return false;

        ollamaExe = FindOllamaExe();
        if (!string.IsNullOrEmpty(ollamaExe))
        {
            _log.LogApp("Ollama installed: " + ollamaExe);
            progress?.Report("Ollama installed.");
            return true;
        }
        _log.LogApp("Ollama not found after install. You may need to run OllamaSetup.exe manually.", true);
        progress?.Report("Run OllamaSetup.exe manually if needed.");
        return false;
    }

    public static string? FindOllamaExe()
    {
        var candidates = new[]
        {
            @"C:\Program Files\Ollama\ollama.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama.exe")
        };
        foreach (var c in candidates)
            if (File.Exists(c)) return c;
        try
        {
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var part in path.Split(';'))
            {
                var exe = Path.Combine(part.Trim(), "ollama.exe");
                if (File.Exists(exe)) return exe;
            }
        }
        catch { }
        return null;
    }

    /// <summary>Finds python.exe in common install locations or PATH. Returns null if not found.</summary>
    public static string? FindPythonExe()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new[]
        {
            Path.Combine(PythonTargetDir, "python.exe"),
            Path.Combine(localAppData, "Programs", "Python", "Python311", "python.exe"),
            Path.Combine(localAppData, "Programs", "Python", "Python312", "python.exe"),
            Path.Combine(localAppData, "Programs", "Python", "Python313", "python.exe"),
            @"C:\Program Files\Python311\python.exe",
            @"C:\Program Files\Python312\python.exe"
        };
        foreach (var c in candidates)
        {
            if (!string.IsNullOrEmpty(c) && File.Exists(c))
                return c;
        }
        try
        {
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var part in path.Split(';'))
            {
                var dir = part.Trim();
                if (string.IsNullOrEmpty(dir)) continue;
                var exe = Path.Combine(dir, "python.exe");
                if (File.Exists(exe)) return exe;
            }
        }
        catch { }
        return null;
    }

    public async Task<bool> InstallWebUIAsync(IProgress<string>? progress, CancellationToken ct)
    {
        progress?.Report("Checking Python for WebUI...");
        var pythonExe = FindPythonExe();
        if (string.IsNullOrEmpty(pythonExe))
        {
            _log.LogApp("Python not found. Install Python 3.11 first (python.org) or ensure it is in PATH.", true);
            progress?.Report("Install Python first.");
            return false;
        }

        var venv = _settings.WebUIVenv;
        var openWebuiExe = Path.Combine(venv, "Scripts", "open-webui.exe");
        if (File.Exists(openWebuiExe))
        {
            _log.LogApp("Open WebUI already installed at " + openWebuiExe);
            progress?.Report("Open WebUI already installed.");
            return true;
        }

        progress?.Report("Creating venv...");
        Directory.CreateDirectory(_settings.WebUIDir);
        _log.LogApp("Creating venv: " + venv);
        var createVenv = new ProcessStartInfo
        {
            FileName = pythonExe,
            Arguments = $"-m venv \"{venv}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        try
        {
            using (var p = Process.Start(createVenv))
            {
                if (p == null) { _log.LogApp("Failed to start venv creation.", true); return false; }
                await p.WaitForExitAsync(ct);
                if (p.ExitCode != 0)
                {
                    var err = await p.StandardError.ReadToEndAsync(ct);
                    _log.LogApp("venv failed: " + err, true);
                    return false;
                }
            }
        }
        catch (Exception ex)
        {
            _log.LogApp("venv error: " + ex.Message, true);
            return false;
        }

        var pipExe = Path.Combine(venv, "Scripts", "python.exe");
        if (!File.Exists(pipExe)) { _log.LogApp("venv Scripts not found.", true); return false; }

        progress?.Report("Upgrading pip...");
        _log.LogApp("Upgrading pip...");
        await RunPipeAsync(pipExe, "-m pip install -U pip wheel setuptools", progress, ct);
        progress?.Report("Installing open-webui...");
        _log.LogApp("Installing open-webui...");
        await RunPipeAsync(pipExe, "-m pip install -U open-webui", progress, ct);

        if (File.Exists(openWebuiExe))
        {
            _log.LogApp("Open WebUI installed: " + openWebuiExe);
            progress?.Report("Open WebUI installed.");
            return true;
        }
        _log.LogApp("open-webui.exe not found after install.", true);
        return false;
    }

    private async Task RunPipeAsync(string pythonExe, string args, IProgress<string>? progress, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = pythonExe,
            Arguments = args,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var p = Process.Start(psi);
        if (p == null) return;
        var outTask = p.StandardOutput.ReadToEndAsync(ct);
        var errTask = p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        var outStr = await outTask;
        var errStr = await errTask;
        if (!string.IsNullOrWhiteSpace(outStr)) _log.LogApp(outStr.Trim());
        if (!string.IsNullOrWhiteSpace(errStr)) _log.LogApp(errStr.Trim(), isError: p.ExitCode != 0);
    }

    public async Task<bool> InstallCaddyAsync(IProgress<string>? progress, CancellationToken ct)
    {
        progress?.Report("Checking Caddy...");
        if (File.Exists(_settings.CaddyExe))
        {
            _log.LogApp("Caddy already installed at " + _settings.CaddyExe);
            progress?.Report("Caddy already installed.");
            return true;
        }

        var caddyEntry = DownloadManifest.Caddy;
        progress?.Report("Downloading Caddy...");
        _log.LogApp("Downloading Caddy " + caddyEntry.Version + " from " + caddyEntry.Url);
        var dest = Path.Combine(_settings.DownloadsDir, "caddy.zip");
        if (!await DownloadFileWithRetryAsync(caddyEntry.Url, dest, "Caddy", progress, ct))
            return false;

        if (!VerifyDownloadSha256(dest, caddyEntry.ExpectedSha256, "Caddy", progress))
            return false;

        progress?.Report("Extracting Caddy...");
        Directory.CreateDirectory(_settings.CaddyDir);
        try
        {
            using var archive = ZipFile.OpenRead(dest);
            var entry = archive.GetEntry("caddy.exe") ?? archive.Entries.FirstOrDefault(e =>
                e.Name.Equals("caddy.exe", StringComparison.OrdinalIgnoreCase));
            if (entry == null)
            {
                _log.LogApp("caddy.exe not found in zip.", true);
                return false;
            }
            entry.ExtractToFile(_settings.CaddyExe, overwrite: true);
        }
        catch (Exception ex)
        {
            _log.LogApp("Caddy extract failed: " + ex.Message, true);
            return false;
        }

        if (File.Exists(_settings.CaddyExe))
        {
            _log.LogApp("Caddy installed: " + _settings.CaddyExe);
            progress?.Report("Caddy installed.");
            return true;
        }
        return false;
    }

    public void WriteCaddyfile(string? serverIpOverride = null)
    {
        var ip = serverIpOverride ?? NetworkInfo.GetDetectedIPv4();
        var path = _settings.CaddyfilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var certDir = Path.Combine(_settings.CaddyDataDir, "pki", "authorities", "local").Replace("\\", "/");
        // Include 127.0.0.1 so local health checks and Test LAN work (Caddy otherwise binds only to LAN IP)
        // /cert/ serves the root CA for other PCs to download (they must accept the warning once, then install the cert)
        var content = $@"https://{ip}, https://127.0.0.1 {{
    tls internal
    handle_path /cert/* {{
        root * {certDir}
        file_server
    }}
    reverse_proxy 127.0.0.1:{_settings.WebUIPort}
    header {{
        -Server
    }}
}}
";
        File.WriteAllText(path, content);
        _log.LogApp("Wrote Caddyfile: " + path + " (bind: " + ip + ")");
    }

    /// <summary>Download with one retry on failure (transient network resilience).</summary>
    private async Task<bool> DownloadFileWithRetryAsync(string url, string dest, string componentName, IProgress<string>? progress, CancellationToken ct)
    {
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                if (attempt > 1)
                {
                    _log.LogApp(componentName + " download retrying (" + attempt + "/2)...");
                    progress?.Report("Retrying download in 2s...");
                    await Task.Delay(2000, ct);
                }
                await DownloadFileAsync(url, dest, progress, ct);
                return true;
            }
            catch (Exception ex)
            {
                _log.LogApp(componentName + " download failed (attempt " + attempt + "/2): " + ex.Message, true);
                if (attempt == 1)
                    progress?.Report("Download failed. Retrying once...");
                else
                {
                    progress?.Report("Download failed after retry. You can try again or download manually.");
                    return false;
                }
            }
        }
        return false;
    }

    private async Task DownloadFileAsync(string url, string dest, IProgress<string>? progress, CancellationToken ct)
    {
        using var response = await HttpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        await using var fs = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);
        var buffer = new byte[81920];
        long received = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            await fs.WriteAsync(buffer.AsMemory(0, read), ct);
            received += read;
            progress?.Report($"Downloaded {received / 1024 / 1024} MB" + (total.HasValue ? $" / {total.Value / 1024 / 1024} MB" : ""));
        }
    }

    private async Task<bool> RunPythonInstallerWithRetryAsync(string installerPath, IProgress<string>? progress, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = "/quiet InstallAllUsers=1 PrependPath=1 TargetDir=" + PythonTargetDir,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                if (attempt > 1)
                {
                    _log.LogApp("Python installer retrying (" + attempt + "/2)...");
                    progress?.Report("Retrying Python install...");
                    await Task.Delay(2000, ct);
                }
                _log.LogApp("Running installer: " + installerPath);
                using var p = Process.Start(psi);
                if (p == null) { _log.LogApp("Failed to start Python installer.", true); continue; }
                await p.WaitForExitAsync(ct);
                if (p.ExitCode == 0) return true;
                _log.LogApp("Python installer exited with code " + p.ExitCode + (attempt < 2 ? " (will retry)." : ""), true);
                if (attempt == 2) progress?.Report("Install may have failed. Try running the installer manually.");
            }
            catch (Exception ex)
            {
                _log.LogApp("Python install error: " + ex.Message + (attempt < 2 ? " (will retry)." : ""), true);
                if (attempt == 2) return false;
            }
        }
        return false;
    }

    private async Task<bool> RunOllamaInstallerWithRetryAsync(string installerPath, IProgress<string>? progress, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = "/VERYSILENT /SP- /NORESTART",
            UseShellExecute = false,
            CreateNoWindow = true
        };
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                if (attempt > 1)
                {
                    _log.LogApp("Ollama installer retrying (" + attempt + "/2)...");
                    progress?.Report("Retrying Ollama install...");
                    await Task.Delay(2000, ct);
                }
                _log.LogApp("Running Ollama installer: " + installerPath);
                using var p = Process.Start(psi);
                if (p == null) { _log.LogApp("Failed to start Ollama installer.", true); continue; }
                await p.WaitForExitAsync(ct);
                if (FindOllamaExe() != null) return true;
                if (attempt == 2)
                {
                    _log.LogApp("Ollama not found after install. Use 'Open Ollama installer' to run manually.", true);
                    progress?.Report("Run OllamaSetup.exe manually if needed.");
                }
            }
            catch (Exception ex)
            {
                _log.LogApp("Ollama install error: " + ex.Message + (attempt < 2 ? " (will retry)." : ""), true);
                if (attempt == 2) progress?.Report("Silent install failed. Use 'Open installer' to run manually.");
            }
        }
        return FindOllamaExe() != null;
    }

    /// <summary>
    /// Verifies file SHA256 when expectedHex is non-null. Returns false on mismatch and logs/aborts.
    /// </summary>
    private bool VerifyDownloadSha256(string filePath, string? expectedHex, string componentName, IProgress<string>? progress)
    {
        if (string.IsNullOrWhiteSpace(expectedHex))
        {
            _log.LogApp("SHA256 not configured for " + componentName + "; skipping integrity check.");
            return true;
        }
        progress?.Report("Verifying " + componentName + " download (SHA256)...");
        try
        {
            var actual = ComputeFileSha256Hex(filePath);
            var expected = expectedHex.Trim().Replace(" ", "").ToUpperInvariant();
            if (string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                _log.LogApp(componentName + " SHA256 OK.");
                return true;
            }
            _log.LogApp(componentName + " SHA256 MISMATCH. Expected: " + expected + " Got: " + actual, true);
            progress?.Report("Download integrity check FAILED. Aborting install. Delete the file and retry or update DownloadManifest.");
            return false;
        }
        catch (Exception ex)
        {
            _log.LogApp("SHA256 check failed: " + ex.Message, true);
            progress?.Report("Integrity check error. Aborting install.");
            return false;
        }
    }

    private static string ComputeFileSha256Hex(string filePath)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(filePath);
        var hash = sha.ComputeHash(fs);
        return Convert.ToHexString(hash);
    }

    public string GetPythonExe() => FindPythonExe() ?? Path.Combine(PythonTargetDir, "python.exe");
    public string GetOpenWebUIExe() => Path.Combine(_settings.WebUIVenv, "Scripts", "open-webui.exe");
}
