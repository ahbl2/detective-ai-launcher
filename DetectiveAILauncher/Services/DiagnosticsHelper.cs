using System.IO;
using System.Text;
using DetectiveAILauncher;

namespace DetectiveAILauncher.Services;

public class DiagnosticsHelper
{
    private readonly AppSettings _settings;
    private readonly LogService _log;
    private readonly ProcessManager _processManager;

    public DiagnosticsHelper(AppSettings settings, LogService log, ProcessManager processManager)
    {
        _settings = settings;
        _log = log;
        _processManager = processManager;
    }

    public string GetDiagnostics()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== Detective AI Launcher Diagnostics ===");
        sb.AppendLine("App Version: " + AppVersion.Version);
        sb.AppendLine("Pinned versions: Python " + DownloadManifest.Python.Version + ", Ollama " + DownloadManifest.Ollama.Version + ", Caddy " + DownloadManifest.Caddy.Version);
        sb.AppendLine("Date: " + DateTime.Now.ToString("O"));
        sb.AppendLine();
        sb.AppendLine("Detected IPv4: " + NetworkInfo.GetDetectedIPv4());
        sb.AppendLine("Override LAN IP: " + (_settings.OverrideLanIp ?? "(none)"));
        sb.AppendLine("BaseDir: " + _settings.BaseDir);
        sb.AppendLine("Python: " + (InstallerService.FindPythonExe() ?? "(not found)"));
        sb.AppendLine("Ollama: " + (InstallerService.FindOllamaExe() ?? "(not found)"));
        sb.AppendLine("Caddy: " + _settings.CaddyExe);
        sb.AppendLine("WebUI venv: " + _settings.WebUIVenv);
        sb.AppendLine("WebUI exe: " + Path.Combine(_settings.WebUIVenv, "Scripts", "open-webui.exe"));
        sb.AppendLine();
        sb.AppendLine("--- Process states ---");
        sb.AppendLine("Ollama: " + _processManager.OllamaState.Status + " PID=" + _processManager.OllamaState.Pid);
        sb.AppendLine("WebUI:  " + _processManager.WebUIState.Status + " PID=" + _processManager.WebUIState.Pid);
        sb.AppendLine("Caddy:  " + _processManager.CaddyState.Status + " PID=" + _processManager.CaddyState.Pid);
        sb.AppendLine();
        sb.AppendLine("--- Port checks ---");
        sb.AppendLine("11434 (Ollama): " + (NetworkInfo.IsPortListening(11434) ? "Listening" : "Not listening"));
        sb.AppendLine(_settings.WebUIPort + " (WebUI):  " + (NetworkInfo.IsPortListening(_settings.WebUIPort) ? "Listening" : "Not listening"));
        sb.AppendLine(_settings.HttpsPort + " (HTTPS):   " + (NetworkInfo.IsPortListening(_settings.HttpsPort) ? "Listening" : "Not listening"));
        sb.AppendLine();
        sb.AppendLine("--- Last 50 lines of logs ---");
        sb.AppendLine(_log.GetLastLines(LogSource.All, 50));
        return sb.ToString();
    }
}
