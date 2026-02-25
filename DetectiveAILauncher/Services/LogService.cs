using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace DetectiveAILauncher.Services;

public enum LogSource { All, Ollama, WebUI, Caddy, App }

public class LogEntry
{
    public DateTime Timestamp { get; init; }
    public LogSource Source { get; init; }
    public string Message { get; init; } = "";
    public bool IsError { get; init; }

    public string Formatted => $"[{Timestamp:HH:mm:ss}] [{Source}] {Message}";
}

public class LogService
{
    private readonly string _logsDir;
    private readonly ConcurrentQueue<LogEntry> _recentEntries = new();
    private const int MaxRecentEntries = 2000;
    private readonly object _fileLock = new();
    private readonly int _maxLinesPerFile = 5000;

    public event Action<LogEntry>? OnLogEntry;

    public LogService(string baseDir)
    {
        _logsDir = Path.Combine(baseDir, "logs");
        try { Directory.CreateDirectory(_logsDir); } catch { }
    }

    public void Log(LogSource source, string message, bool isError = false)
    {
        var entry = new LogEntry
        {
            Timestamp = DateTime.Now,
            Source = source,
            Message = message,
            IsError = isError
        };
        Enqueue(entry);
        WriteToFile(source, entry.Formatted);
        OnLogEntry?.Invoke(entry);
    }

    public void LogApp(string message, bool isError = false) => Log(LogSource.App, message, isError);

    private void Enqueue(LogEntry entry)
    {
        _recentEntries.Enqueue(entry);
        while (_recentEntries.Count > MaxRecentEntries && _recentEntries.TryDequeue(out _)) { }
    }

    private void WriteToFile(LogSource source, string line)
    {
        if (source == LogSource.All) return;
        var file = Path.Combine(_logsDir, $"{source.ToString().ToLowerInvariant()}.log");
        lock (_fileLock)
        {
            try
            {
                File.AppendAllText(file, line + Environment.NewLine, Encoding.UTF8);
            }
            catch { /* ignore */ }
        }
    }

    public IReadOnlyList<LogEntry> GetRecentEntries() => _recentEntries.ToArray();

    public string GetLogFilePath(LogSource source)
    {
        if (source == LogSource.All) return _logsDir;
        return Path.Combine(_logsDir, $"{source.ToString().ToLowerInvariant()}.log");
    }

    public string GetLastLines(LogSource source, int count = 50)
    {
        var path = GetLogFilePath(source);
        if (source == LogSource.All)
        {
            var sb = new StringBuilder();
            foreach (var s in new[] { LogSource.Ollama, LogSource.WebUI, LogSource.Caddy, LogSource.App })
            {
                var p = GetLogFilePath(s);
                if (File.Exists(p))
                {
                    sb.AppendLine($"=== {s}.log (last {count} lines) ===");
                    sb.AppendLine(ReadLastLines(p, count));
                }
            }
            return sb.ToString();
        }
        return File.Exists(path) ? ReadLastLines(path, count) : "";
    }

    private static string ReadLastLines(string path, int count)
    {
        try
        {
            var lines = File.ReadAllLines(path);
            var start = Math.Max(0, lines.Length - count);
            return string.Join(Environment.NewLine, lines.Skip(start));
        }
        catch { return ""; }
    }
}
