using System.Text;
using N14L18.Core;
using N14L18.Core.Interfaces;

namespace N14L18.Services;

/// <summary>
/// Thread-safe rotating local file logger. Never logs file contents.
/// </summary>
public sealed class LoggingService : ILoggingService
{
    private readonly object _lock = new();
    private readonly string _logsDirectory;
    private readonly Func<bool> _isEnabled;

    public LoggingService(string? logsDirectory = null, Func<bool>? isEnabled = null)
    {
        _logsDirectory = string.IsNullOrWhiteSpace(logsDirectory) ? AppConstants.GetLogsDirectory() : logsDirectory;
        _isEnabled = isEnabled ?? (() => true);
    }

    public string LogsDirectory => _logsDirectory;

    public void Info(string message) => Write("INFO", message);
    public void Warning(string message) => Write("WARN", message);

    public void Error(string message, Exception? ex = null)
    {
        string text = ex == null
            ? message
            : $"{message} | {ex.GetType().Name}: {ex.Message}";
        Write("ERROR", text);
    }

    public void ClearLogs()
    {
        lock (_lock)
        {
            if (!Directory.Exists(_logsDirectory)) return;
            foreach (string file in Directory.EnumerateFiles(_logsDirectory, "*.log"))
            {
                try { File.Delete(file); } catch { }
            }
        }
    }

    private void Write(string level, string message)
    {
        if (!_isEnabled()) return;
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(_logsDirectory);
                string logFile = Path.Combine(_logsDirectory, $"n14l18-{DateTime.Now:yyyyMMdd}.log");

                if (File.Exists(logFile) && new FileInfo(logFile).Length >= AppConstants.MaxSingleLogFileBytes)
                {
                    string rotated = Path.Combine(_logsDirectory, $"n14l18-{DateTime.Now:yyyyMMdd-HHmmss-fff}.log");
                    File.Move(logFile, rotated, overwrite: true);
                }

                string sanitized = message.Replace('\r', ' ').Replace('\n', ' ');
                if (sanitized.Length > 2000) sanitized = sanitized[..2000] + "...";
                string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {sanitized}{Environment.NewLine}";
                File.AppendAllText(logFile, line, Encoding.UTF8);

                EnforceTotalSizeCap();
            }
            catch
            {
                // Logging must never crash the application.
            }
        }
    }

    private void EnforceTotalSizeCap()
    {
        var files = new DirectoryInfo(_logsDirectory)
            .GetFiles("*.log")
            .OrderBy(f => f.LastWriteTimeUtc)
            .ToList();

        long total = files.Sum(f => f.Length);
        int index = 0;
        while (total > AppConstants.MaxTotalLogBytes && index < files.Count - 1)
        {
            try
            {
                total -= files[index].Length;
                files[index].Delete();
            }
            catch { }
            index++;
        }
    }
}
