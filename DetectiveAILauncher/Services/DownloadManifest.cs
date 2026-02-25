namespace DetectiveAILauncher.Services;

/// <summary>
/// Pinned download definitions with optional SHA256 for integrity checks.
/// Update version, URL, and ExpectedSha256 when upgrading components.
/// </summary>
public static class DownloadManifest
{
    public sealed record Entry(string Version, string Url, string? ExpectedSha256);

    // Python 3.11.x Windows x64 - https://www.python.org/downloads/
    public static readonly Entry Python = new(
        Version: "3.11.9",
        Url: "https://www.python.org/ftp/python/3.11.9/python-3.11.9-amd64.exe",
        ExpectedSha256: null // Optional: set from https://www.python.org/downloads/release/python-3119/
    );

    // Ollama Windows installer - https://ollama.com/download
    public static readonly Entry Ollama = new(
        Version: "0.11.0",
        Url: "https://ollama.com/download/OllamaSetup.exe",
        ExpectedSha256: null // Ollama redirects; skip hash or update when pinned
    );

    // Caddy Windows amd64 - https://github.com/caddyserver/caddy/releases
    public static readonly Entry Caddy = new(
        Version: "2.7.6",
        Url: "https://github.com/caddyserver/caddy/releases/download/v2.7.6/caddy_2.7.6_windows_amd64.zip",
        ExpectedSha256: null // Set from GitHub release checksums when available
    );
}
