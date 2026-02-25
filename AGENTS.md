# AGENTS.md

## Cursor Cloud specific instructions

### Overview

This is a **Windows-only .NET 8 WPF desktop application** (DetectiveAILauncher). It is a system-tray app that installs and manages Python 3.11, Ollama, Open WebUI, and Caddy as hidden child processes on Windows.

### Development on Linux (Cloud Agent)

- **Target framework:** `net8.0-windows` with both `UseWPF` and `UseWindowsForms` enabled.
- **Cross-compilation:** Set `EnableWindowsTargeting=true` (env var or MSBuild property) for `dotnet restore` and `dotnet format` to work on Linux. This is already configured in `~/.bashrc`.
- **Build limitation:** `dotnet build` produces 2 type-ambiguity errors (`Application` and `Timer`) that only occur on Linux cross-compilation. On Windows, the WPF XAML code generator resolves these types. These are not real code bugs — the project builds cleanly on Windows.
- **No tests:** The repository has no automated test projects or test frameworks.
- **Cannot run:** The application requires Windows (WPF + system tray). It cannot be executed on Linux.

### Key commands

| Task | Command |
|------|---------|
| Restore packages | `dotnet restore DetectiveAILauncher.sln` |
| Lint (code style) | `dotnet format DetectiveAILauncher.sln --verify-no-changes --severity warn` |
| Lint (info-level) | `dotnet format DetectiveAILauncher.sln --verify-no-changes --severity info` |
| Build (cross-compile) | `dotnet build DetectiveAILauncher.sln -c Debug` (expect 2 WPF/WinForms ambiguity errors on Linux) |

All commands require `EnableWindowsTargeting=true` in the environment (already set in `~/.bashrc`).

### Project structure

- `DetectiveAILauncher.sln` — Solution file
- `DetectiveAILauncher/` — Single project directory
  - `DetectiveAILauncher.csproj` — Project file (net8.0-windows, WPF+WinForms)
  - `App.xaml` / `App.xaml.cs` — WPF application entry point
  - `MainWindow.xaml` / `MainWindow.xaml.cs` — Main UI window
  - `Services/` — Business logic (process management, installer, downloads, networking, logging)
- `build/` — PowerShell publish scripts (Windows only)
