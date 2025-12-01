using System.Collections.Concurrent;
using System.IO;

namespace CyberEventMacro.Services;

/// <summary>
/// Thread-safe file logging service
/// </summary>
public class FileLoggerService : IDisposable
{
    private readonly string _logDirectory;
    private readonly string _logFilePath;
    private readonly ConcurrentQueue<string> _logQueue;
    private readonly System.Timers.Timer _flushTimer;
    private readonly object _writeLock = new();
    private bool _disposed;
    
    public bool IsEnabled { get; set; } = true;
    public string LogFilePath => _logFilePath;

    public FileLoggerService()
    {
        _logDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CyberEventMacro", "logs");
        
        Directory.CreateDirectory(_logDirectory);
        
        // Create a new log file for each day
        var fileName = $"CyberEventMacro_{DateTime.Now:yyyy-MM-dd}.log";
        _logFilePath = Path.Combine(_logDirectory, fileName);
        
        _logQueue = new ConcurrentQueue<string>();
        
        // Flush logs periodically
        _flushTimer = new System.Timers.Timer(1000); // Flush every second
        _flushTimer.Elapsed += (s, e) => FlushLogs();
        _flushTimer.Start();
        
        // Write header on startup
        WriteHeader();
    }

    private void WriteHeader()
    {
        var separator = new string('=', 80);
        var header = $"""
            
            {separator}
            CyberEventMacro Log Session Started
            Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}
            Machine: {Environment.MachineName}
            User: {Environment.UserName}
            OS: {Environment.OSVersion}
            {separator}
            
            """;
        
        Log("INFO", "Application", header);
    }

    public void Log(string level, string category, string message)
    {
        if (!IsEnabled) return;
        
        var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
        var logLine = $"[{timestamp}] [{level,-5}] [{category,-15}] {message}";
        _logQueue.Enqueue(logLine);
    }

    public void LogEvent(string message) => Log("EVENT", "TeamsEvent", message);
    public void LogRule(string message) => Log("RULE", "RuleProcessor", message);
    public void LogAction(string message) => Log("ACTION", "ActionExecutor", message);
    public void LogDebug(string message) => Log("DEBUG", "Debug", message);
    public void LogError(string message) => Log("ERROR", "Error", message);
    public void LogInfo(string message) => Log("INFO", "Info", message);
    public void LogTeams(string message) => Log("TEAMS", "TeamsMonitor", message);

    public void LogRuleProcessing(string ruleName, bool matches, bool canTrigger, DateTime? lastTriggered, int cooldown, string eventDetails)
    {
        var logMessage = $"""
            --- Rule Evaluation ---
            Rule Name: {ruleName}
            Event Details: {eventDetails}
            Matches: {matches}
            Can Trigger: {canTrigger}
            Last Triggered: {(lastTriggered?.ToString("HH:mm:ss.fff") ?? "never")}
            Cooldown: {cooldown}s
            Current Time: {DateTime.Now:HH:mm:ss.fff}
            Time Since Last Trigger: {(lastTriggered.HasValue ? $"{(DateTime.Now - lastTriggered.Value).TotalSeconds:F3}s" : "N/A")}
            Result: {(matches && canTrigger ? "WILL TRIGGER" : "WILL NOT TRIGGER")}
            -----------------------
            """;
        
        LogRule(logMessage);
    }

    public void LogEventDetected(string eventType, string? oldStatus, string? newStatus, string source)
    {
        var logMessage = $"""
            === Teams Event Detected ===
            Event Type: {eventType}
            Old Status: {oldStatus ?? "N/A"}
            New Status: {newStatus ?? "N/A"}
            Source: {source}
            Timestamp: {DateTime.Now:HH:mm:ss.fff}
            =============================
            """;
        
        LogEvent(logMessage);
    }

    public void LogActionExecution(string ruleName, string actionType, string actionDetails, bool success, string message)
    {
        var logMessage = $"""
            +++ Action Execution +++
            Rule: {ruleName}
            Action Type: {actionType}
            Details: {actionDetails}
            Success: {success}
            Message: {message}
            Timestamp: {DateTime.Now:HH:mm:ss.fff}
            ++++++++++++++++++++++++
            """;
        
        LogAction(logMessage);
    }

    private void FlushLogs()
    {
        if (_logQueue.IsEmpty) return;
        
        lock (_writeLock)
        {
            try
            {
                using var writer = new StreamWriter(_logFilePath, append: true);
                
                while (_logQueue.TryDequeue(out var logLine))
                {
                    writer.WriteLine(logLine);
                }
                
                writer.Flush();
            }
            catch (Exception ex)
            {
                // Can't log to file, write to debug output
                System.Diagnostics.Debug.WriteLine($"FileLoggerService error: {ex.Message}");
            }
        }
    }

    public void CleanupOldLogs(int daysToKeep = 7)
    {
        try
        {
            var cutoffDate = DateTime.Now.AddDays(-daysToKeep);
            var logFiles = Directory.GetFiles(_logDirectory, "CyberEventMacro_*.log");
            
            foreach (var file in logFiles)
            {
                var fileInfo = new FileInfo(file);
                if (fileInfo.CreationTime < cutoffDate)
                {
                    fileInfo.Delete();
                    LogInfo($"Deleted old log file: {fileInfo.Name}");
                }
            }
        }
        catch (Exception ex)
        {
            LogError($"Failed to cleanup old logs: {ex.Message}");
        }
    }

    public string[] GetRecentLogFiles()
    {
        try
        {
            return Directory.GetFiles(_logDirectory, "CyberEventMacro_*.log")
                .OrderByDescending(f => f)
                .ToArray();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        
        _flushTimer.Stop();
        _flushTimer.Dispose();
        
        // Final flush
        FlushLogs();
        
        Log("INFO", "Application", "Application shutting down");
        FlushLogs();
    }
}
