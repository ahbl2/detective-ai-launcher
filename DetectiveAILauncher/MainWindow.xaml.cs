using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DetectiveAILauncher.Services;
using Microsoft.Win32;
using Clipboard = System.Windows.Clipboard;
using MessageBox = System.Windows.MessageBox;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace DetectiveAILauncher;

public partial class MainWindow
{
    private readonly AppSettings _settings;
    private readonly LogService _log;
    private readonly ProcessManager _processManager;
    private readonly InstallerService _installer;
    private readonly StartupManager _startup;
    private readonly CertExportService _certExport;
    private readonly DiagnosticsHelper _diagnostics;
    private readonly ReachabilityHelper _reachability;
    private readonly VersionDetectorService _versionDetector;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private bool _allowClose;
    private bool _isBusy; // Start/Stop/Restart in progress
    private string _busyAction = ""; // "start", "stop", or "restart" for button label

    public MainWindow()
    {
        _settings = AppSettings.Load();
        _log = new LogService(_settings.BaseDir);
        _processManager = new ProcessManager(_settings, _log);
        _installer = new InstallerService(_settings, _log);
        _startup = new StartupManager(_settings, _log);
        _certExport = new CertExportService(_settings);
        _diagnostics = new DiagnosticsHelper(_settings, _log, _processManager);
        _reachability = new ReachabilityHelper(_settings);
        _versionDetector = new VersionDetectorService(_settings);

        InitializeComponent();

        _log.LogApp("Detective AI Launcher started.");
        _processManager.OnStateChanged += UpdateStatusIndicators;
        _log.OnLogEntry += OnLogEntry;

        Loaded += MainWindow_Loaded;
        Title = $"{AppVersion.DisplayName} v{AppVersion.Version}";
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        InitTray();
        LoadSettingsToUi();
        UpdateStatusIndicators();
        UpdateLanUrl();
        RefreshLogView();
        _processManager.StartHealthChecks();
        // Regenerate Caddyfile on start so SERVER_IP is current (e.g. after network change)
        _installer.WriteCaddyfile(_settings.OverrideLanIp);

        if (_settings.StartMinimizedToTray)
        {
            Hide();
            _trayIcon?.ShowBalloonTip(3000, "Detective AI Launcher", "Running in system tray. Double-click to open.", System.Windows.Forms.ToolTipIcon.Info);
        }

        CertInstructions.Text = CertExportService.GetCertTrustInstructions();
        FirewallInstructions.Text = FirewallHelper.GetManualFirewallInstructions(_settings.HttpsPort);
    }

    private void BtnOpenCertFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = _certExport.CertFolderPath;
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
            MessageBox.Show("Cert folder created at " + folder + ". Start Caddy once to generate root.crt.", "Open Cert Folder", MessageBoxButton.OK);
        }
        Process.Start(new ProcessStartInfo { FileName = "explorer.exe", ArgumentList = { folder }, UseShellExecute = true });
    }

    private void InitTray()
    {
        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Visible = true,
            Text = "Detective AI Launcher"
        };
        _trayIcon.DoubleClick += (_, _) => { Show(); WindowState = WindowState.Normal; Activate(); };
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => { Show(); WindowState = WindowState.Normal; Activate(); });
        menu.Items.Add("Start All", null, (_, _) => _ = StartAllAsync());
        menu.Items.Add("Stop All", null, (_, _) => _ = StopAllAsync());
        menu.Items.Add("Open WebUI", null, (_, _) => OpenWebUI());
        menu.Items.Add("Copy WebUI URL", null, (_, _) => CopyUrl());
        menu.Items.Add("Export Root CA Cert", null, (_, _) => ExportCert());
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApp());
        _trayIcon.ContextMenuStrip = menu;
    }

    private void UpdateTrayTooltip()
    {
        var o = _processManager.OllamaState.Status;
        var w = _processManager.WebUIState.Status;
        var c = _processManager.CaddyState.Status;
        var url = _settings.OverrideLanIp ?? NetworkInfo.GetDetectedIPv4();
        var tip = $"Ollama: {o} | WebUI: {w} | Caddy: {c}\nhttps://{url}/";
        _trayIcon!.Text = tip;
    }

    private void UpdateStatusIndicators()
    {
        Dispatcher.Invoke(() =>
        {
            UpdateOne(OllamaIndicator, OllamaStatusText, OllamaPidText, _processManager.OllamaState);
            UpdateOne(WebUIIndicator, WebUIStatusText, WebUIPidText, _processManager.WebUIState);
            UpdateOne(CaddyIndicator, CaddyStatusText, CaddyPidText, _processManager.CaddyState);
            UpdateLanUrl();
            UpdateTrayTooltip();
            UpdateActionButtonsState();
        });
    }

    private void UpdateActionButtonsState()
    {
        var enabled = !_isBusy;
        BtnStartAll.IsEnabled = enabled;
        BtnStopAll.IsEnabled = enabled;
        BtnRestartAll.IsEnabled = enabled;
        BtnInstallRepair.IsEnabled = enabled;
        BtnStartAll.Content = _isBusy && _busyAction == "start" ? "Starting..." : "Start All";
        BtnStopAll.Content = _isBusy && _busyAction == "stop" ? "Stopping..." : "Stop All";
        BtnRestartAll.Content = _isBusy && _busyAction == "restart" ? "Restarting..." : "Restart All";
    }

    private static void UpdateOne(System.Windows.Shapes.Ellipse ellipse, System.Windows.Controls.TextBlock statusText, System.Windows.Controls.TextBlock pidText, ComponentState state)
    {
        ellipse.Fill = state.Status switch
        {
            ComponentStatus.Running => new SolidColorBrush(Colors.Green),
            ComponentStatus.Starting => new SolidColorBrush(Colors.Orange),
            ComponentStatus.Error => new SolidColorBrush(Colors.Orange),
            _ => new SolidColorBrush(Colors.Gray)
        };
        statusText.Text = state.Status.ToString();
        pidText.Text = state.Pid.HasValue ? $"PID {state.Pid}" : "";
    }

    private void UpdateLanUrl()
    {
        var ip = _settings.OverrideLanIp ?? NetworkInfo.GetDetectedIPv4();
        LanUrlBox.Text = $"https://{ip}/";
    }

    private void OnLogEntry(LogEntry entry)
    {
        Dispatcher.BeginInvoke(() =>
        {
            var filter = LogFilterCombo.SelectedIndex;
            if (filter > 0 && (int)entry.Source != filter) return;
            var existing = LogViewBox.Text;
            var line = entry.Formatted + Environment.NewLine;
            LogViewBox.Text = existing.Length + line.Length > 50000
                ? existing.Substring(existing.Length - 40000) + line
                : existing + line;
        });
    }

    private void RefreshLogView()
    {
        if (_log == null || LogFilterCombo == null || LogViewBox == null)
            return;
        var filter = LogFilterCombo.SelectedIndex;
        LogSource src = filter switch { 0 => LogSource.All, 1 => LogSource.Ollama, 2 => LogSource.WebUI, 3 => LogSource.Caddy, _ => LogSource.App };
        var entries = _log.GetRecentEntries();
        var filtered = filter == 0 ? entries : entries.Where(e => e.Source == src).ToList();
        LogViewBox.Text = string.Join(Environment.NewLine, filtered.Select(e => e.Formatted));
    }

    private void LogFilter_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        RefreshLogView();
    }

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
        }
    }

    private void ExitApp()
    {
        _allowClose = true;
        _processManager.StopHealthChecks();
        _ = _processManager.StopAllAsync();
        _trayIcon?.Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    private void BtnInstallRepair_Click(object sender, RoutedEventArgs e) => _ = RunInstallRepairAll();

    private async Task RunInstallRepairAll()
    {
        _isBusy = true;
        SetInstallButtonsEnabled(false);
        InstallLogBox.Clear();
        AppendInstallLog("=== Install/Repair All ===\r\n");
        try
        {
            _installer.EnsureDirectories();
            var progress = new Progress<string>(s => AppendInstallLog(s + "\r\n"));
            await _installer.InstallPythonAsync(progress, CancellationToken.None);
            await _installer.InstallOllamaAsync(progress, CancellationToken.None);
            await _installer.InstallWebUIAsync(progress, CancellationToken.None);
            await _installer.InstallCaddyAsync(progress, CancellationToken.None);
            _installer.WriteCaddyfile(_settings.OverrideLanIp);
            AppendInstallLog("Done.\r\n");
        }
        finally
        {
            SetInstallButtonsEnabled(true);
            _isBusy = false;
            UpdateActionButtonsState();
        }
    }

    private void SetInstallButtonsEnabled(bool enabled)
    {
        BtnInstallAll.IsEnabled = enabled;
        BtnInstallPython.IsEnabled = enabled;
        BtnInstallOllama.IsEnabled = enabled;
        BtnInstallWebUI.IsEnabled = enabled;
        BtnInstallCaddy.IsEnabled = enabled;
    }

    private void AppendInstallLog(string text)
    {
        Dispatcher.Invoke(() =>
        {
            InstallLogBox.AppendText(text);
            InstallLogBox.ScrollToEnd();
        });
    }

    private void BtnStartAll_Click(object sender, RoutedEventArgs e) => _ = StartAllAsync();
    private void BtnStopAll_Click(object sender, RoutedEventArgs e) => _ = StopAllAsync();
    private void BtnRestartAll_Click(object sender, RoutedEventArgs e) => _ = RestartAllAsync();

    private async Task StartAllAsync()
    {
        if (_isBusy) return;
        OperationStatusText.Text = "Checking ports...";
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var inUse = await Task.Run(() => _processManager.GetPortsInUse());
        if (inUse.Count > 0)
        {
            var msg = "The following ports appear to be in use:\n\n"
                + string.Join("\n", inUse.Select(x => $"  • {x.Port} ({x.Label})"))
                + "\n\nAnother application may be using them. Start anyway?";
            if (MessageBox.Show(msg, "Ports in use", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                OperationStatusText.Text = "";
                return;
            }
        }
        _isBusy = true;
        _busyAction = "start";
        OperationStatusText.Text = "Starting Ollama...";
        UpdateActionButtonsState();
        await Dispatcher.Yield(DispatcherPriority.Send);
        try
        {
            var progress = new Progress<string>(s => { OperationStatusText.Text = s; UpdateActionButtonsState(); });
            await _processManager.StartAllAsync(progress);
        }
        finally { _isBusy = false; _busyAction = ""; OperationStatusText.Text = ""; UpdateActionButtonsState(); }
    }

    private async Task StopAllAsync()
    {
        if (_isBusy) return;
        _isBusy = true;
        _busyAction = "stop";
        OperationStatusText.Text = "Stopping components...";
        UpdateActionButtonsState();
        await Dispatcher.Yield(DispatcherPriority.Send);
        try
        {
            var progress = new Progress<string>(s => { OperationStatusText.Text = s; UpdateActionButtonsState(); });
            await _processManager.StopAllAsync(progress);
        }
        finally { _isBusy = false; _busyAction = ""; OperationStatusText.Text = ""; UpdateActionButtonsState(); }
    }

    private async Task RestartAllAsync()
    {
        if (_isBusy) return;
        _isBusy = true;
        _busyAction = "restart";
        OperationStatusText.Text = "Restarting...";
        UpdateActionButtonsState();
        await Dispatcher.Yield(DispatcherPriority.Send);
        try
        {
            var progress = new Progress<string>(s => { OperationStatusText.Text = s; UpdateActionButtonsState(); });
            await _processManager.RestartAllAsync(progress);
        }
        finally { _isBusy = false; _busyAction = ""; OperationStatusText.Text = ""; UpdateActionButtonsState(); }
    }

    private void BtnOpenWebUI_Click(object sender, RoutedEventArgs e) => OpenWebUI();
    private void OpenWebUI()
    {
        var url = LanUrlBox.Text.Trim();
        if (!string.IsNullOrEmpty(url))
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
    }

    private void BtnCopyUrl_Click(object sender, RoutedEventArgs e) => CopyUrl();

    private async void BtnTestLanUrl_Click(object sender, RoutedEventArgs e)
    {
        BtnTestLanUrl.IsEnabled = false;
        BtnLaunchFromTest.Visibility = Visibility.Collapsed;
        TestLanUrlResult.Text = "Testing...";
        TestLanUrlResult.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Colors.Gray);
        TestLanUrlResult.ToolTip = null;
        try
        {
            var (success, reason) = await Task.Run(() => _reachability.TestLanUrl());
            TestLanUrlResult.Text = success ? "PASS" : "FAIL";
            TestLanUrlResult.Foreground = success ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Colors.Green) : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Colors.DarkRed);
            TestLanUrlResult.ToolTip = reason;
            BtnLaunchFromTest.Visibility = success ? Visibility.Visible : Visibility.Collapsed;
            _log.LogApp("Test LAN URL: " + reason);
        }
        finally
        {
            BtnTestLanUrl.IsEnabled = true;
        }
    }

    private void BtnLaunchFromTest_Click(object sender, RoutedEventArgs e) => OpenWebUI();

    private async void BtnCheckVersions_Click(object sender, RoutedEventArgs e)
    {
        BtnCheckVersions.IsEnabled = false;
        BtnCheckVersions.Content = "Checking...";
        try
        {
            var results = await _versionDetector.DetectAllAsync();
            var win = new VersionCheckWindow
            {
                Owner = this
            };
            win.SetResults(results);
            win.ShowDialog();
            _log.LogApp("Version check completed.");
        }
        catch (Exception ex)
        {
            _log.LogApp("Version check failed: " + ex.Message, true);
            MessageBox.Show("Version check failed: " + ex.Message, "Check Versions", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            BtnCheckVersions.Content = "Check Versions";
            BtnCheckVersions.IsEnabled = true;
        }
    }

    private void BtnRegenerateCaddyfile_Click(object sender, RoutedEventArgs e)
    {
        _installer.WriteCaddyfile(_settings.OverrideLanIp);
        UpdateLanUrl();
        _log.LogApp("Caddyfile regenerated. Restart Caddy for changes to take effect.");
        MessageBox.Show("Caddyfile regenerated. Restart Caddy (e.g. Restart All) for changes to take effect.", "Caddyfile", MessageBoxButton.OK);
    }

    private void CopyUrl()
    {
        try
        {
            Clipboard.SetText(LanUrlBox.Text.Trim());
            _log.LogApp("URL copied to clipboard.");
        }
        catch { }
    }

    private void BtnInstallAll_Click(object sender, RoutedEventArgs e) => _ = RunInstallRepairAll();

    private async void BtnInstallPython_Click(object sender, RoutedEventArgs e)
    {
        InstallLogBox.Clear();
        var progress = new Progress<string>(s => AppendInstallLog(s + "\r\n"));
        _installer.EnsureDirectories();
        await _installer.InstallPythonAsync(progress, CancellationToken.None);
    }

    private async void BtnInstallOllama_Click(object sender, RoutedEventArgs e)
    {
        InstallLogBox.Clear();
        var progress = new Progress<string>(s => AppendInstallLog(s + "\r\n"));
        _installer.EnsureDirectories();
        await _installer.InstallOllamaAsync(progress, CancellationToken.None);
    }

    private async void BtnInstallWebUI_Click(object sender, RoutedEventArgs e)
    {
        InstallLogBox.Clear();
        var progress = new Progress<string>(s => AppendInstallLog(s + "\r\n"));
        _installer.EnsureDirectories();
        await _installer.InstallWebUIAsync(progress, CancellationToken.None);
    }

    private async void BtnInstallCaddy_Click(object sender, RoutedEventArgs e)
    {
        InstallLogBox.Clear();
        var progress = new Progress<string>(s => AppendInstallLog(s + "\r\n"));
        _installer.EnsureDirectories();
        await _installer.InstallCaddyAsync(progress, CancellationToken.None);
        _installer.WriteCaddyfile(_settings.OverrideLanIp);
    }

    private void LoadSettingsToUi()
    {
        SettingsBaseDir.Text = _settings.BaseDir;
        SettingsWebUIPort.Text = _settings.WebUIPort.ToString();
        SettingsHttpsPort.Text = _settings.HttpsPort.ToString();
        SettingsOverrideIp.Text = _settings.OverrideLanIp ?? "";
        SettingsRunAtLogin.IsChecked = _startup.IsTaskInstalled();
        SettingsStartMinimized.IsChecked = _settings.StartMinimizedToTray;
        SettingsAutoRestartCrashed.IsChecked = _settings.AutoRestartCrashedComponents;
    }

    private void BtnSaveSettings_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(SettingsWebUIPort.Text, out var webPort) || webPort <= 0) webPort = 8080;
        if (!int.TryParse(SettingsHttpsPort.Text, out var httpsPort) || httpsPort <= 0) httpsPort = 443;
        _settings.BaseDir = SettingsBaseDir.Text.Trim();
        if (string.IsNullOrEmpty(_settings.BaseDir)) _settings.BaseDir = @"C:\Services";
        _settings.WebUIPort = webPort;
        _settings.HttpsPort = httpsPort;
        _settings.OverrideLanIp = string.IsNullOrWhiteSpace(SettingsOverrideIp.Text) ? null : SettingsOverrideIp.Text.Trim();
        _settings.StartMinimizedToTray = SettingsStartMinimized.IsChecked == true;
        _settings.AutoRestartCrashedComponents = SettingsAutoRestartCrashed.IsChecked == true;
        _settings.Save();
        _log.LogApp("Settings saved. Restart the app for base path changes to take full effect.");
    }

    private void SettingsRunAtLogin_Changed(object sender, RoutedEventArgs e)
    {
        _startup.SetRunAtLogin(SettingsRunAtLogin.IsChecked == true);
    }

    private void BtnExportCert_Click(object sender, RoutedEventArgs e)
    {
        if (!_certExport.RootCaExists())
        {
            MessageBox.Show(CertExportService.GetMessageWhenRootCaMissing(), "Export certificate", MessageBoxButton.OK);
            return;
        }
        var dlg = new SaveFileDialog
        {
            Filter = "Certificate (*.crt)|*.crt|All files|*.*",
            FileName = "caddy-internal-root.crt",
            DefaultExt = ".crt"
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                File.Copy(_certExport.RootCaPath, dlg.FileName, overwrite: true);
                MessageBox.Show("Certificate saved to " + dlg.FileName + "\r\n\r\n" + CertExportService.GetCertTrustInstructions(), "Export certificate", MessageBoxButton.OK);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Export failed: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void ExportCert()
    {
        if (!_certExport.RootCaExists())
        {
            MessageBox.Show(CertExportService.GetMessageWhenRootCaMissing(), "Export certificate", MessageBoxButton.OK);
            return;
        }
        var dlg = new SaveFileDialog
        {
            Filter = "Certificate (*.crt)|*.crt|All files|*.*",
            FileName = "caddy-internal-root.crt",
            DefaultExt = ".crt"
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                File.Copy(_certExport.RootCaPath, dlg.FileName, overwrite: true);
                MessageBox.Show("Certificate saved. " + CertExportService.GetCertTrustInstructions(), "Export certificate", MessageBoxButton.OK);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Export failed: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void BtnAddFirewallRule_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = FirewallHelper.AddInboundTcpRule("Detective AI Launcher HTTPS", _settings.HttpsPort);
        MessageBox.Show(msg, ok ? "Firewall" : "Firewall (may need admin)", MessageBoxButton.OK);
    }

    private void BtnCopyDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_diagnostics.GetDiagnostics());
            _log.LogApp("Diagnostics copied to clipboard.");
            MessageBox.Show("Diagnostics copied to clipboard.", "Diagnostics", MessageBoxButton.OK);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Copy failed: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnSaveDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "Text files (*.txt)|*.txt|All files|*.*",
            FileName = "DetectiveAILauncher-diagnostics-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt",
            DefaultExt = ".txt"
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                File.WriteAllText(dlg.FileName, _diagnostics.GetDiagnostics());
                _log.LogApp("Diagnostics saved to " + dlg.FileName);
                MessageBox.Show("Saved to " + dlg.FileName, "Diagnostics", MessageBoxButton.OK);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Save failed: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void BtnAbout_Click(object sender, RoutedEventArgs e)
    {
        var msg = $"{AppVersion.DisplayName} v{AppVersion.Version}\n\n"
            + "Installs and runs Python 3.11, Ollama, Open WebUI, and Caddy.\n"
            + "Exposes WebUI over HTTPS on your LAN (no console windows).\n\n"
            + "• Status: Start/Stop components, test LAN URL, regenerate Caddyfile.\n"
            + "• Install/Repair: Install or repair each component.\n"
            + "• Logs: View component logs; use Copy diagnostics for support.\n"
            + "• Settings: Base path, ports, run at login, export root CA, firewall.\n\n"
            + "Run as administrator for Install/Repair and firewall rule.";
        MessageBox.Show(msg, "About " + AppVersion.DisplayName, MessageBoxButton.OK);
    }

    private void BtnOpenLogsFolder_Click(object sender, RoutedEventArgs e)
    {
        var dir = _settings.LogsDir;
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo { FileName = "explorer.exe", ArgumentList = { dir }, UseShellExecute = true });
    }

    private void BtnOpenDownloadsFolder_Click(object sender, RoutedEventArgs e)
    {
        var dir = _settings.DownloadsDir;
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo { FileName = "explorer.exe", ArgumentList = { dir }, UseShellExecute = true });
    }

    private void BtnOpenOllamaInstaller_Click(object sender, RoutedEventArgs e)
    {
        var installerPath = Path.Combine(_settings.DownloadsDir, "OllamaSetup.exe");
        if (File.Exists(installerPath))
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = installerPath, UseShellExecute = true });
                _log.LogApp("Opened Ollama installer: " + installerPath);
            }
            catch (Exception ex)
            {
                _log.LogApp("Failed to start Ollama installer: " + ex.Message, true);
                MessageBox.Show("Could not start installer: " + ex.Message, "Ollama", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        else
        {
            if (!Directory.Exists(_settings.DownloadsDir)) Directory.CreateDirectory(_settings.DownloadsDir);
            Process.Start(new ProcessStartInfo { FileName = "explorer.exe", ArgumentList = { _settings.DownloadsDir }, UseShellExecute = true });
            _log.LogApp("OllamaSetup.exe not found; opened Downloads folder. Run Install Ollama first to download.");
            MessageBox.Show("OllamaSetup.exe not in Downloads. Run \"Install Ollama\" to download it, or copy the installer there and click again.", "Ollama", MessageBoxButton.OK);
        }
    }
}
