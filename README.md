# Detective AI Launcher

A single Windows tray application that installs and runs **Python 3.11**, **Ollama**, **Open WebUI** (in a venv), and **Caddy**, then exposes Open WebUI over HTTPS on your local network with no console windows.

## Requirements

- **Windows 10 or 11** (for running the app)
- **.NET 8 SDK** (only for **building/publishing** the app; see below)
- No Docker; no NSSM or Windows Services (user-mode processes only)

**End users do NOT need .NET runtime or SDK installed.** The app is published as a **self-contained** executable that includes the .NET runtime. Copy the published folder to any Windows 10/11 machine and run `DetectiveAILauncher.exe`.

---

## Publishing (for distributors / developers)

To produce a self-contained app that runs on machines **without** .NET installed:

1. Install [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on your **build** machine.
2. Open PowerShell in the project folder and run:
   ```powershell
   .\build\build-release.ps1
   ```
3. Output is in **`publish\win-x64\`**: a folder containing `DetectiveAILauncher.exe` and all required native/runtime files.
4. **Copy the entire `publish\win-x64\` folder** to the target Windows machine (e.g. via USB, network share, or installer).
5. On the target machine, run **`DetectiveAILauncher.exe`**. No .NET install is needed.

The published app behaves the same as when run from Visual Studio: it runs as a **tray app** (no console window), writes data under **C:\Services** (or the base path set in Settings), and **launches Ollama/WebUI/Caddy as hidden child processes** (no command prompt popups).

Optional scripts in `build\`:

- **`build-release-arm64.ps1`** – same as above but for **Windows ARM64** (e.g. Snapdragon, ARM Surface). Output: `publish\win-arm64\`.
- **`build-singlefile.ps1`** – publishes a **single .exe** to `publish\singlefile\win-x64\`. Use only if you need one file; folder publish is the default and more reliable with WPF and tray icon.

Manual publish (if you prefer not to use the script):

```powershell
dotnet publish DetectiveAILauncher\DetectiveAILauncher.csproj -c Release -r win-x64 --self-contained true -o .\publish\win-x64 /p:PublishReadyToRun=true /p:PublishTrimmed=false
```

---

## How to build (development only)

If you are only building (not publishing) for local development:

```powershell
cd "c:\AI install app"
dotnet restore DetectiveAILauncher.sln
dotnet build DetectiveAILauncher.sln -c Release
```

Output: `DetectiveAILauncher\bin\Release\net8.0-windows\DetectiveAILauncher.exe` (requires .NET 8 runtime on that machine unless you run a self-contained publish).

## Pinned download versions

The app uses pinned URLs (and optional SHA256 checks) for locked-down environments. See `Services/DownloadManifest.cs`:

| Component | Version  | URL (pinned) |
|-----------|----------|--------------|
| Python    | 3.11.9   | python.org/ftp/python/3.11.9/python-3.11.9-amd64.exe |
| Ollama    | (latest) | ollama.com/download/OllamaSetup.exe |
| Caddy     | 2.7.6    | github.com/caddyserver/caddy/releases/download/v2.7.6/caddy_2.7.6_windows_amd64.zip |

Optional: set `ExpectedSha256` in `DownloadManifest.cs` for each entry to enable integrity checks after download. On mismatch, install is aborted and an error is shown in the UI logs.

## How to run

1. Run `DetectiveAILauncher.exe`. The app starts **minimized to the system tray** by default.
2. Double-click the tray icon (or use the tray menu **Open**) to open the window.
3. **First run:** go to **Install/Repair** and click **Install/Repair All** to install Python, Ollama, Open WebUI, and Caddy under `C:\Services` (configurable in Settings).
4. In **Status**, click **Start All** to start Ollama, Open WebUI, and Caddy (all run hidden, no command prompt windows).
5. **LAN WebUI address** is shown as `https://<YourIP>/`. Use **Open WebUI** or **Copy URL** to open or share it.
6. Use **Test LAN URL** to verify Caddy and WebUI are reachable via HTTPS locally.
7. Use **Regenerate Caddyfile** if your server IP changed (e.g. after network change); then restart Caddy.

## Default directories

All paths are under **Base directory** (default `C:\Services`), configurable in **Settings**:

| Component | Paths |
|-----------|--------|
| Caddy | `C:\Services\caddy\caddy.exe`, `Caddyfile`, `C:\Services\caddy\data` |
| WebUI | Venv: `C:\Services\webui\venv`, Data: `C:\Services\webui\data` |
| Logs | `C:\Services\logs` |
| Downloads | `C:\Services\downloads` |

- **WebUI** binds only to **127.0.0.1:8080** (localhost).
- **Caddy** listens on **HTTPS (port 443)** on the LAN IP and reverse-proxies to 127.0.0.1:8080 using **TLS internal** (no external domain or certs).

## How to trust the certificate on other PCs

Caddy uses **tls internal**, so it creates its own root CA. Other PCs will show a certificate warning until you install that root CA:

1. On the **machine running Detective AI Launcher**, start Caddy at least once (e.g. **Start All**), then **Settings** → **Export Caddy Root CA**. Save `caddy-internal-root.crt` and copy it to the other PC. If the cert is missing, use **Open Cert Folder** to open the Caddy data folder; the cert is generated on first Caddy run.
2. On the **other PC**, press **Win+R**, type **certlm.msc**, press Enter.
3. Expand **Trusted Root Certification Authorities** → right-click **Certificates** → **All Tasks** → **Import**.
4. Select the exported **root.crt** and complete the wizard.
5. Restart the browser, then open **https://\<LAN_IP\>/**. The certificate should be trusted.

Until the CA is trusted, browsers will show a certificate warning; that is expected for internal Caddy TLS.

## Run at login

- In **Settings**, enable **Run at login**. This creates a **Scheduled Task** (via **Task Scheduler**) that runs the app at user logon—no NSSM or Windows Service.
- Disable the toggle to remove the task.

## Administrator rights

- **Run as administrator** is required for:
  - **Install/Repair** (installing Python, Ollama, Open WebUI, Caddy under `C:\Services` or custom base path).
  - **Add Windows Firewall rule** (inbound 443) in Settings.
- The app itself can run as a normal user for **Start All** / **Stop All** and tray use; only install/repair and firewall need elevation.

## Firewall

- Only **port 443** (HTTPS) needs to be reachable from other PCs; **8080** must not be opened.
- Use **Settings** → **Add Windows Firewall rule (inbound 443)** to add the rule (requires administrator). If it fails, use the on-screen instructions to add the rule manually via **wf.msc**.

## Troubleshooting

### SmartScreen or "Windows protected your PC"

- Unpublished or unsigned executables may trigger SmartScreen. On the warning dialog:
  - Click **More info**, then **Run anyway**.
- In locked-down or enterprise environments, admins may need to allow the app via AppLocker, WDAC, or endpoint policy. The app is a standard .NET 8 WPF executable; no special drivers or kernel components.

### SentinelOne (or other AV) killing processes

- Some security products terminate Ollama, Open WebUI, or Caddy when they are started by another process.
- **What you’ll see:** Status shows **Error** or **Stopped** shortly after **Start All**; the **Logs** tab shows the process exiting or being killed.
- **What to do:** Add exclusions for:
  - `C:\Services\caddy\caddy.exe`
  - `C:\Services\webui\venv\Scripts\open-webui.exe` (and the Python executable in that venv)
  - Ollama install path (e.g. `C:\Program Files\Ollama\ollama.exe`)
- Alternatively, run **Ollama** once from a normal command prompt or Start menu so your AV “learns” it, then use the launcher to start/stop as needed.

### Copy diagnostics

- Use **Settings** → **Copy diagnostics** to copy a summary (version, IP, paths, process states, port checks, last log lines) to the clipboard for support or debugging.

### Ports in use

- Defaults: **8080** (WebUI, localhost only), **443** (Caddy HTTPS), **11434** (Ollama). Change WebUI/HTTPS ports in **Settings** if needed; then run **Install/Repair** again so the Caddyfile is regenerated.

### Python / Ollama / WebUI not found

- Run **Install/Repair** (or the specific component from **Install/Repair** tab). If an installer fails (e.g. Ollama silent install), the UI will show instructions; you can run the installer manually and then retry.

### Download integrity (SHA256) failure

- If you set `ExpectedSha256` in `DownloadManifest.cs` and the download fails the check, the install is aborted. Delete the file in `C:\Services\downloads` and retry, or update the manifest with the correct hash from the vendor’s release page.

### Run at login task not created

- The app uses **schtasks** to create/remove the task. Check **Logs** for schtasks stdout/stderr. If the path to the app contains spaces, the task is quoted correctly; ensure you run the app from a path the task can launch.

---

## Quick checklist (production)

1. **Install/Repair All** → run once to install Python, Ollama, Open WebUI, and Caddy.
2. **Start All** → start Ollama, WebUI, and Caddy (hidden, no console windows).
3. **Open WebUI** → open the LAN URL in the browser (or use **Test LAN URL** to verify).
4. **Export Root CA** (Settings) → save `caddy-internal-root.crt`.
5. **Install cert on other PCs** → certlm.msc → Trusted Root CA → Import the saved `.crt`.
6. **Access from other PCs** → `https://<server-ip>/` (use the LAN WebUI address shown in Status).

---

## Source code

The project is in Git. To clone and build:

```bash
git clone https://github.com/YOUR_USERNAME/detective-ai-launcher.git
cd detective-ai-launcher
.\build\build-release.ps1
```

Replace `YOUR_USERNAME/detective-ai-launcher` with your GitHub repo URL.

## License

Use as you see fit for the Detective AI Launcher project.
