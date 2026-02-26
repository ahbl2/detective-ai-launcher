using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;

namespace DetectiveAILauncher.Services;

public enum ComponentStatus { Stopped, Running, Starting, Error }

public class ComponentState
{
    public ComponentStatus Status { get; set; }
    public int? Pid { get; set; }
    public string? LastError { get; set; }
}

public class ProcessManager
{
    private readonly AppSettings _settings;
    private readonly LogService _log;
    private Process? _ollamaProcess;
    private Process? _webuiProcess;
    private Process? _caddyProcess;
    private readonly HttpClient _httpClient;
    private readonly HttpClientHandler _httpHandler;
    private System.Threading.Timer? _healthTimer;
    private const int HealthIntervalMs = 10_000;
    private const int GracefulStopMs = 15000;
    private const int AutoRestartCooldownSeconds = 60;
    private DateTime _lastOllamaStart = DateTime.MinValue;
    private DateTime _lastWebUIStart = DateTime.MinValue;
    private DateTime _lastCaddyStart = DateTime.MinValue;

    public ComponentState OllamaState { get; } = new();
    public ComponentState WebUIState { get; } = new();
    public ComponentState CaddyState { get; } = new();

    public event Action? OnStateChanged;

    /// <summary>Returns (port, label) for each of Ollama/WebUI/Caddy ports that are currently in use. Call before Start All to warn the user.</summary>
    public IReadOnlyList<(int Port, string Label)> GetPortsInUse()
    {
        var list = new List<(int, string)>();
        if (NetworkInfo.IsPortListening(11434, "127.0.0.1"))
            list.Add((11434, "Ollama"));
        if (NetworkInfo.IsPortListening(_settings.WebUIPort, "127.0.0.1"))
            list.Add((_settings.WebUIPort, "WebUI"));
        if (NetworkInfo.IsPortListening(_settings.HttpsPort, "127.0.0.1"))
            list.Add((_settings.HttpsPort, "HTTPS (Caddy)"));
        return list;
    }

    public ProcessManager(AppSettings settings, LogService log)
    {
        _settings = settings;
        _log = log;
        _httpHandler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true
        };
        _httpClient = new HttpClient(_httpHandler) { Timeout = TimeSpan.FromSeconds(5) };
    }

    public void StartHealthChecks()
    {
        _healthTimer?.Dispose();
        _healthTimer = new System.Threading.Timer(_ => CheckHealth(), null, 0, HealthIntervalMs);
    }

    public void StopHealthChecks()
    {
        _healthTimer?.Dispose();
        _healthTimer = null;
    }

    private void CheckHealth()
    {
        CheckOllama();
        CheckWebUI();
        CheckCaddy();
        OnStateChanged?.Invoke();
    }

    private void CheckOllama()
    {
        if (_ollamaProcess?.HasExited == true)
        {
            var wasOurProcess = _ollamaProcess != null;
            _ollamaProcess = null;
            OllamaState.Status = ComponentStatus.Stopped;
            OllamaState.Pid = null;
            if (wasOurProcess && _settings.AutoRestartCrashedComponents && (DateTime.UtcNow - _lastOllamaStart).TotalSeconds >= AutoRestartCooldownSeconds)
            {
                _log.Log(LogSource.Ollama, "Ollama exited unexpectedly; auto-restarting.");
                _ = StartOllamaAsync();
            }
            return;
        }
        try
        {
            var r = _httpClient.GetAsync("http://127.0.0.1:11434/api/tags").GetAwaiter().GetResult();
            if (r.IsSuccessStatusCode)
            {
                OllamaState.Status = ComponentStatus.Running;
                OllamaState.Pid = _ollamaProcess?.Id;
                OllamaState.LastError = null;
            }
            else
            {
                OllamaState.Status = ComponentStatus.Error;
                OllamaState.LastError = "HTTP " + (int)r.StatusCode;
            }
        }
        catch
        {
            if (_ollamaProcess != null && !_ollamaProcess.HasExited)
                OllamaState.Status = ComponentStatus.Error;
            else
                OllamaState.Status = ComponentStatus.Stopped;
            OllamaState.Pid = _ollamaProcess?.Id;
        }
    }

    private const int WebUIStartupGraceSeconds = 90;

    private void CheckWebUI()
    {
        if (_webuiProcess?.HasExited == true)
        {
            var wasOurProcess = _webuiProcess != null;
            _webuiProcess = null;
            WebUIState.Status = ComponentStatus.Stopped;
            WebUIState.Pid = null;
            if (wasOurProcess && _settings.AutoRestartCrashedComponents && (DateTime.UtcNow - _lastWebUIStart).TotalSeconds >= AutoRestartCooldownSeconds)
            {
                _log.Log(LogSource.WebUI, "WebUI exited unexpectedly; auto-restarting.");
                _ = StartWebUIAsync();
            }
            return;
        }
        try
        {
            var r = _httpClient.GetAsync("http://127.0.0.1:" + _settings.WebUIPort + "/").GetAwaiter().GetResult();
            if (r.IsSuccessStatusCode)
            {
                WebUIState.Status = ComponentStatus.Running;
            }
            else
            {
                var inGrace = _webuiProcess != null && (DateTime.UtcNow - _lastWebUIStart).TotalSeconds < WebUIStartupGraceSeconds;
                WebUIState.Status = inGrace ? ComponentStatus.Starting : ComponentStatus.Error;
            }
            WebUIState.Pid = _webuiProcess?.Id;
            if (!r.IsSuccessStatusCode) WebUIState.LastError = "HTTP " + (int)r.StatusCode;
        }
        catch
        {
            if (_webuiProcess != null && !_webuiProcess.HasExited)
            {
                var inGrace = (DateTime.UtcNow - _lastWebUIStart).TotalSeconds < WebUIStartupGraceSeconds;
                WebUIState.Status = inGrace ? ComponentStatus.Starting : ComponentStatus.Error;
            }
            else
                WebUIState.Status = ComponentStatus.Stopped;
            WebUIState.Pid = _webuiProcess?.Id;
        }
    }

    private const int CaddyStartupGraceSeconds = 45;

    private void CheckCaddy()
    {
        if (_caddyProcess?.HasExited == true)
        {
            var wasOurProcess = _caddyProcess != null;
            _caddyProcess = null;
            CaddyState.Status = ComponentStatus.Stopped;
            CaddyState.Pid = null;
            if (wasOurProcess && _settings.AutoRestartCrashedComponents && (DateTime.UtcNow - _lastCaddyStart).TotalSeconds >= AutoRestartCooldownSeconds)
            {
                _log.Log(LogSource.Caddy, "Caddy exited unexpectedly; auto-restarting.");
                _ = StartCaddyAsync();
            }
            return;
        }
        var portOk = NetworkInfo.IsPortListening(_settings.HttpsPort, "127.0.0.1");
        if (portOk)
        {
            try
            {
                var r = _httpClient.GetAsync("https://127.0.0.1:" + _settings.HttpsPort + "/").GetAwaiter().GetResult();
                if (r.IsSuccessStatusCode)
                    CaddyState.Status = ComponentStatus.Running;
                else
                {
                    var inGrace = _caddyProcess != null && (DateTime.UtcNow - _lastCaddyStart).TotalSeconds < CaddyStartupGraceSeconds;
                    CaddyState.Status = inGrace ? ComponentStatus.Starting : ComponentStatus.Error;
                }
                CaddyState.Pid = _caddyProcess?.Id;
            }
            catch
            {
                if (_caddyProcess != null && !_caddyProcess.HasExited)
                {
                    var inGrace = (DateTime.UtcNow - _lastCaddyStart).TotalSeconds < CaddyStartupGraceSeconds;
                    CaddyState.Status = inGrace ? ComponentStatus.Starting : ComponentStatus.Error;
                }
                else
                    CaddyState.Status = ComponentStatus.Stopped;
                CaddyState.Pid = _caddyProcess?.Id;
            }
        }
        else
        {
            if (_caddyProcess != null && !_caddyProcess.HasExited)
            {
                var inGrace = (DateTime.UtcNow - _lastCaddyStart).TotalSeconds < CaddyStartupGraceSeconds;
                CaddyState.Status = inGrace ? ComponentStatus.Starting : ComponentStatus.Error;
            }
            else
                CaddyState.Status = ComponentStatus.Stopped;
            CaddyState.Pid = _caddyProcess?.Id;
        }
    }

    public async Task StartOllamaAsync()
    {
        var exe = InstallerService.FindOllamaExe();
        if (string.IsNullOrEmpty(exe))
        {
            _log.LogApp("Ollama not found. Install it first.", true);
            OllamaState.Status = ComponentStatus.Error;
            return;
        }
        await StopOllamaAsync();
        _log.Log(LogSource.Ollama, "Starting Ollama: " + exe);
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        try
        {
            _ollamaProcess = Process.Start(psi);
            if (_ollamaProcess == null) { _log.Log(LogSource.Ollama, "Failed to start.", true); return; }
            _lastOllamaStart = DateTime.UtcNow;
            AttachOutput(_ollamaProcess, LogSource.Ollama);
            OllamaState.Status = ComponentStatus.Running;
            OllamaState.Pid = _ollamaProcess.Id;
        }
        catch (Exception ex)
        {
            _log.Log(LogSource.Ollama, "Start failed: " + ex.Message, true);
            OllamaState.Status = ComponentStatus.Error;
        }
        OnStateChanged?.Invoke();
    }

    public async Task StartWebUIAsync()
    {
        var exe = Path.Combine(_settings.WebUIVenv, "Scripts", "open-webui.exe");
        if (!File.Exists(exe))
        {
            _log.Log(LogSource.WebUI, "Open WebUI not found. Install it first.", true);
            WebUIState.Status = ComponentStatus.Error;
            return;
        }
        await StopWebUIAsync();
        _log.Log(LogSource.WebUI, "Starting Open WebUI: " + exe);
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            ArgumentList = { "serve", "--host", "127.0.0.1", "--port", _settings.WebUIPort.ToString() },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = _settings.WebUIDir
        };
        psi.Environment["PYTHONUTF8"] = "1";
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["WEBUI_DIR"] = _settings.WebUIDataDir;
        try
        {
            _webuiProcess = Process.Start(psi);
            if (_webuiProcess == null) { _log.Log(LogSource.WebUI, "Failed to start.", true); return; }
            _lastWebUIStart = DateTime.UtcNow;
            AttachOutput(_webuiProcess, LogSource.WebUI);
            WebUIState.Status = ComponentStatus.Running;
            WebUIState.Pid = _webuiProcess.Id;
        }
        catch (Exception ex)
        {
            _log.Log(LogSource.WebUI, "Start failed: " + ex.Message, true);
            WebUIState.Status = ComponentStatus.Error;
        }
        OnStateChanged?.Invoke();
    }

    public async Task StartCaddyAsync()
    {
        if (!File.Exists(_settings.CaddyExe))
        {
            _log.Log(LogSource.Caddy, "Caddy not found. Install it first.", true);
            CaddyState.Status = ComponentStatus.Error;
            return;
        }
        await StopCaddyAsync();
        _log.Log(LogSource.Caddy, "Starting Caddy: " + _settings.CaddyExe);
        var psi = new ProcessStartInfo
        {
            FileName = _settings.CaddyExe,
            Arguments = "run --config \"" + _settings.CaddyfilePath + "\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = _settings.CaddyDir
        };
        psi.Environment["CADDY_DATA_DIR"] = _settings.CaddyDataDir;
        try
        {
            _caddyProcess = Process.Start(psi);
            if (_caddyProcess == null) { _log.Log(LogSource.Caddy, "Failed to start.", true); return; }
            _lastCaddyStart = DateTime.UtcNow;
            AttachOutput(_caddyProcess, LogSource.Caddy);
            CaddyState.Status = ComponentStatus.Running;
            CaddyState.Pid = _caddyProcess.Id;
        }
        catch (Exception ex)
        {
            _log.Log(LogSource.Caddy, "Start failed: " + ex.Message, true);
            CaddyState.Status = ComponentStatus.Error;
        }
        OnStateChanged?.Invoke();
    }

    private void AttachOutput(Process p, LogSource source)
    {
        var logPath = _log.GetLogFilePath(source);
        void OnLine(string? line, bool err)
        {
            if (string.IsNullOrEmpty(line)) return;
            _log.Log(source, line, isError: err);
        }
        p.OutputDataReceived += (_, e) => { if (e.Data != null) OnLine(e.Data, false); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) OnLine(e.Data, true); };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        p.Exited += (_, _) =>
        {
            _log.Log(source, "Process exited with code " + p.ExitCode);
            OnStateChanged?.Invoke();
        };
        p.EnableRaisingEvents = true;
    }

    public async Task StopOllamaAsync()
    {
        if (_ollamaProcess == null) return;
        await StopProcessAsync(_ollamaProcess, "Ollama", LogSource.Ollama);
        _ollamaProcess = null;
        OllamaState.Status = ComponentStatus.Stopped;
        OllamaState.Pid = null;
        OnStateChanged?.Invoke();
    }

    public async Task StopWebUIAsync()
    {
        if (_webuiProcess == null) return;
        await StopProcessAsync(_webuiProcess, "WebUI", LogSource.WebUI);
        _webuiProcess = null;
        WebUIState.Status = ComponentStatus.Stopped;
        WebUIState.Pid = null;
        OnStateChanged?.Invoke();
    }

    public async Task StopCaddyAsync()
    {
        if (_caddyProcess == null) return;
        await StopProcessAsync(_caddyProcess, "Caddy", LogSource.Caddy);
        _caddyProcess = null;
        CaddyState.Status = ComponentStatus.Stopped;
        CaddyState.Pid = null;
        OnStateChanged?.Invoke();
    }

    private async Task StopProcessAsync(Process p, string name, LogSource source)
    {
        if (p.HasExited) return;
        try
        {
            p.CloseMainWindow();
            await Task.Run(async () =>
            {
                var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(GracefulStopMs));
                while (!p.HasExited && !cts.Token.IsCancellationRequested)
                    await Task.Delay(200, cts.Token);
            }).ConfigureAwait(false);
        }
        catch { }
        if (!p.HasExited)
        {
            _log.Log(source, "Killing " + name + " process tree (PID " + p.Id + ")");
            KillProcessTree(p.Id);
        }
    }

    public async Task StartAllAsync(IProgress<string>? progress = null)
    {
        _log.LogApp("Starting all components...");
        progress?.Report("Starting Ollama...");
        await StartOllamaAsync();
        await Task.Delay(2000);
        progress?.Report("Starting WebUI...");
        await StartWebUIAsync();
        await Task.Delay(2000);
        progress?.Report("Starting Caddy...");
        await StartCaddyAsync();
        progress?.Report("");
    }

    public async Task StopAllAsync(IProgress<string>? progress = null)
    {
        _log.LogApp("Stopping all components...");
        progress?.Report("Stopping components...");
        await Task.WhenAll(StopCaddyAsync(), StopWebUIAsync(), StopOllamaAsync());
        progress?.Report("");
    }

    public async Task RestartAllAsync(IProgress<string>? progress = null)
    {
        await StopAllAsync(progress);
        await Task.Delay(2000);
        await StartAllAsync(progress);
    }

    private static void KillProcessTree(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            p.Kill(entireProcessTree: true);
        }
        catch { }
    }
}
