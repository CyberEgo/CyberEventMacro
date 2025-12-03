using System.IO;
using System.Text.RegularExpressions;
using CyberEventMacro.Models;

namespace CyberEventMacro.Services;

/// <summary>
/// Service for monitoring Microsoft Teams events.
/// 
/// Teams Detection Methods:
/// 1. New Teams (MSIX): Logs in folder %LOCALAPPDATA%\Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\Logs\
///    with dated files like MSTeams_2025-12-01_00-15-10.03.log
/// 2. Classic Teams: Single log file at %LOCALAPPDATA%\Microsoft\Teams\logs.txt
/// 3. Window title monitoring for call/meeting detection
/// 
/// New Teams Log Format:
/// - Timestamp: ISO 8601 format (2025-12-01T00:15:10.310328+00:00)
/// - Thread ID: hex format (0x0000f498)
/// - Log Level: <INFO>, <DBG>, <WARN>, <ERR>
/// - Module: Name of the module (e.g., Window:, native_modules::)
/// - Presence: UserPresenceAction: {availability: Busy|Available|DoNotDisturb}
/// - Calls: tags=CallMonitor, CallHold state changes
/// </summary>
public class TeamsEventService : IDisposable
{
    private readonly ConfigurationService _configService;
    private readonly ActionExecutorService _actionExecutor;
    private readonly FileLoggerService _fileLogger;
    private readonly TeamsUIAutomationService _uiAutomationService;
    private FileSystemWatcher? _logWatcher;
    private FileSystemWatcher? _logFolderWatcher; // Watch for new log files
    private readonly System.Timers.Timer _pollingTimer;
    private readonly System.Timers.Timer _windowMonitorTimer;
    private readonly System.Timers.Timer _heartbeatTimer;
    
    private TeamsPresenceStatus _currentStatus = TeamsPresenceStatus.Unknown;
    private DateTime _lastPollingTime = DateTime.MinValue;
    private int _watcherErrorCount = 0;
    private bool _isInCall = false;
    private bool _isInMeeting = false;
    private bool _isScreenSharing = false;
    private string? _teamsLogPath;
    private string? _teamsLogFolder; // For new Teams log folder
    private long _lastLogPosition = 0;
    private bool _disposed = false;
    private bool _isNewTeams = false; // Track if using new Teams format

    public event EventHandler<TeamsEvent>? EventDetected;
    public event EventHandler<string>? LogMessage;

    public TeamsPresenceStatus CurrentStatus => _currentStatus;
    public bool IsMonitoring { get; private set; }
    public bool IsTeamsRunning => IsTeamsProcessRunning();
    public FileLoggerService FileLogger => _fileLogger;

    public TeamsEventService(ConfigurationService configService, FileLoggerService fileLogger)
    {
        _configService = configService;
        _actionExecutor = new ActionExecutorService();
        _fileLogger = fileLogger;
        
        // Create UI Automation service for mute/camera detection (not available in logs)
        _uiAutomationService = new TeamsUIAutomationService(fileLogger);
        _uiAutomationService.UIEventDetected += OnUIAutomationEventDetected;
        
        // Find Teams log path (handles both new and classic Teams)
        FindTeamsLogPath();
        _fileLogger.LogTeams($"Teams log path: {_teamsLogPath ?? "Not found"}");
        _fileLogger.LogTeams($"Teams log folder: {_teamsLogFolder ?? "Not found"}");
        _fileLogger.LogTeams($"New Teams format: {_isNewTeams}");
        
        // Setup file watchers for logs
        SetupLogWatchers();
        
        // Setup polling timer for presence file
        _pollingTimer = new System.Timers.Timer(_configService.Configuration.Settings.PollingIntervalMs);
        _pollingTimer.Elapsed += OnPollingTimerElapsed;
        
        // Setup window title monitor
        _windowMonitorTimer = new System.Timers.Timer(2000);
        _windowMonitorTimer.Elapsed += OnWindowMonitorTimerElapsed;
        
        // Setup heartbeat timer (logs every 60 seconds to confirm service is alive)
        _heartbeatTimer = new System.Timers.Timer(60000);
        _heartbeatTimer.Elapsed += OnHeartbeatTimerElapsed;
        
        _fileLogger.LogTeams("TeamsEventService initialized");
    }

    private void SetupLogWatchers()
    {
        // Dispose existing watchers
        _logWatcher?.Dispose();
        _logFolderWatcher?.Dispose();
        _watcherErrorCount = 0;
        
        if (_isNewTeams && !string.IsNullOrEmpty(_teamsLogFolder))
        {
            // For new Teams, watch the log folder for new files
            _logFolderWatcher = new FileSystemWatcher(_teamsLogFolder, "MSTeams_*.log")
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.CreationTime,
                InternalBufferSize = 65536 // Increase buffer to prevent overflow
            };
            _logFolderWatcher.Created += OnNewLogFileCreated;
            _logFolderWatcher.Error += OnWatcherError;
            _fileLogger.LogTeams($"FileSystemWatcher configured for new log files in: {_teamsLogFolder}");
        }
        
        if (!string.IsNullOrEmpty(_teamsLogPath) && File.Exists(_teamsLogPath))
        {
            var directory = Path.GetDirectoryName(_teamsLogPath);
            var fileName = Path.GetFileName(_teamsLogPath);
            
            if (directory != null)
            {
                _logWatcher = new FileSystemWatcher(directory, fileName)
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
                    InternalBufferSize = 65536 // Increase buffer to prevent overflow
                };
                _logWatcher.Changed += OnLogFileChanged;
                _logWatcher.Error += OnWatcherError;
                _fileLogger.LogTeams($"FileSystemWatcher configured for: {directory}\\{fileName}");
            }
        }
    }

    private void OnWatcherError(object sender, ErrorEventArgs e)
    {
        var exception = e.GetException();
        _watcherErrorCount++;
        _fileLogger.LogError($"FileSystemWatcher error #{_watcherErrorCount}: {exception.Message}");
        Log($"FileSystemWatcher error: {exception.Message}");
        
        // Try to recover by recreating the watcher
        if (_watcherErrorCount <= 3 && IsMonitoring)
        {
            _fileLogger.LogTeams("Attempting to recover FileSystemWatcher...");
            try
            {
                SetupLogWatchers();
                
                if (_logWatcher != null)
                {
                    _logWatcher.EnableRaisingEvents = true;
                    _fileLogger.LogTeams("Log file watcher recovered");
                }
                
                if (_logFolderWatcher != null)
                {
                    _logFolderWatcher.EnableRaisingEvents = true;
                    _fileLogger.LogTeams("Log folder watcher recovered");
                }
            }
            catch (Exception ex)
            {
                _fileLogger.LogError($"Failed to recover FileSystemWatcher: {ex.Message}");
            }
        }
        else if (_watcherErrorCount > 3)
        {
            _fileLogger.LogError("Too many FileSystemWatcher errors, relying on polling timer only");
        }
    }

    private void OnNewLogFileCreated(object sender, FileSystemEventArgs e)
    {
        // A new log file was created, switch to monitoring it
        _fileLogger.LogTeams($"New Teams log file detected: {e.FullPath}");
        _teamsLogPath = e.FullPath;
        
        // Skip to end of the new log file to avoid processing historical events
        // that were written before the rotation
        SkipToEndOfLogFile();
        _fileLogger.LogTeams($"Skipping historical entries in new log file");
        
        // Update file watcher
        SetupLogWatchers();
    }

    public void StartMonitoring()
    {
        if (IsMonitoring) return;
        
        IsMonitoring = true;
        _fileLogger.LogTeams("=== MONITORING STARTED ===");
        _fileLogger.LogTeams($"Teams running: {IsTeamsRunning}");
        _fileLogger.LogTeams($"Current status: {_currentStatus}");
        _fileLogger.LogTeams($"Is new Teams: {_isNewTeams}");
        _fileLogger.LogTeams($"Number of rules: {_configService.Configuration.Rules.Count}");
        
        foreach (var rule in _configService.Configuration.Rules)
        {
            _fileLogger.LogRule($"Loaded rule: '{rule.Name}' | Enabled: {rule.IsEnabled} | Trigger: {rule.Trigger.EventType} | Cooldown: {rule.CooldownSeconds}s");
        }
        
        // Read initial presence
        ReadPresenceFromFile();
        
        // Skip to end of log file to avoid processing historical events
        SkipToEndOfLogFile();
        
        // Start watchers
        if (_logWatcher != null)
        {
            _logWatcher.EnableRaisingEvents = true;
            _fileLogger.LogTeams("Log file watcher enabled");
        }
        
        if (_logFolderWatcher != null)
        {
            _logFolderWatcher.EnableRaisingEvents = true;
            _fileLogger.LogTeams("Log folder watcher enabled (for new log files)");
        }
        
        _pollingTimer.Start();
        _windowMonitorTimer.Start();
        _heartbeatTimer.Start();
        _uiAutomationService.StartMonitoring();
        _lastPollingTime = DateTime.Now;
        _fileLogger.LogTeams($"Polling timer started (interval: {_configService.Configuration.Settings.PollingIntervalMs}ms)");
        _fileLogger.LogTeams("Heartbeat timer started (interval: 60s)");
        _fileLogger.LogTeams("UI Automation monitoring started (for mute/camera detection)");
        
        Log("Teams monitoring started");
    }

    public void StopMonitoring()
    {
        if (!IsMonitoring) return;
        
        IsMonitoring = false;
        _fileLogger.LogTeams("=== MONITORING STOPPED ===");
        
        if (_logWatcher != null)
        {
            _logWatcher.EnableRaisingEvents = false;
        }
        
        if (_logFolderWatcher != null)
        {
            _logFolderWatcher.EnableRaisingEvents = false;
        }
        
        _pollingTimer.Stop();
        _windowMonitorTimer.Stop();
        _heartbeatTimer.Stop();
        _uiAutomationService.StopMonitoring();
        
        Log("Teams monitoring stopped");
    }

    private void FindTeamsLogPath()
    {
        // Check custom path from settings first
        var customPath = _configService.Configuration.Settings.TeamsLogPath;
        if (!string.IsNullOrEmpty(customPath))
        {
            if (File.Exists(customPath))
            {
                _teamsLogPath = customPath;
                return;
            }
            if (Directory.Exists(customPath))
            {
                _teamsLogFolder = customPath;
                _isNewTeams = true;
                FindLatestNewTeamsLog();
                return;
            }
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        
        // New Teams (MSIX) - Search for MSTeams package folder dynamically
        // The package name contains a hash that can vary between installations
        var packagesFolder = Path.Combine(localAppData, "Packages");
        if (Directory.Exists(packagesFolder))
        {
            try
            {
                var teamsPackage = Directory.GetDirectories(packagesFolder, "MSTeams_*")
                    .FirstOrDefault();
                
                if (teamsPackage != null)
                {
                    var newTeamsLogFolder = Path.Combine(teamsPackage, @"LocalCache\Microsoft\MSTeams\Logs");
                    if (Directory.Exists(newTeamsLogFolder))
                    {
                        _teamsLogFolder = newTeamsLogFolder;
                        _isNewTeams = true;
                        FindLatestNewTeamsLog();
                        _fileLogger.LogTeams($"Found new Teams log folder: {newTeamsLogFolder}");
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                _fileLogger.LogError($"Error searching for Teams package: {ex.Message}");
            }
        }
        
        // Classic Teams - single log file
        var classicTeamsLogPath = Path.Combine(localAppData, @"Microsoft\Teams\logs.txt");
        if (File.Exists(classicTeamsLogPath))
        {
            _teamsLogPath = classicTeamsLogPath;
            _isNewTeams = false;
            _fileLogger.LogTeams($"Found classic Teams log: {classicTeamsLogPath}");
            return;
        }

        _fileLogger.LogInfo("No Teams log location found");
    }

    private void FindLatestNewTeamsLog()
    {
        if (string.IsNullOrEmpty(_teamsLogFolder) || !Directory.Exists(_teamsLogFolder))
            return;
        
        try
        {
            var logFiles = Directory.GetFiles(_teamsLogFolder, "MSTeams_*.log")
                .Select(f => new FileInfo(f))
                .OrderByDescending(f => f.LastWriteTime)
                .ToList();
            
            if (logFiles.Any())
            {
                _teamsLogPath = logFiles.First().FullName;
                _fileLogger.LogTeams($"Latest new Teams log: {_teamsLogPath}");
            }
            else
            {
                _fileLogger.LogTeams($"No log files found in: {_teamsLogFolder}");
            }
        }
        catch (Exception ex)
        {
            _fileLogger.LogError($"Error finding latest Teams log: {ex.Message}");
        }
    }

    /// <summary>
    /// Skip to the end of the current log file to avoid processing historical events.
    /// This ensures we only react to events that happen AFTER the app starts monitoring.
    /// </summary>
    private void SkipToEndOfLogFile()
    {
        if (string.IsNullOrEmpty(_teamsLogPath) || !File.Exists(_teamsLogPath))
            return;
        
        try
        {
            var fileInfo = new FileInfo(_teamsLogPath);
            _lastLogPosition = fileInfo.Length;
            _fileLogger.LogTeams($"Skipped to end of log file (position: {_lastLogPosition} bytes)");
            _fileLogger.LogTeams("Historical log entries will be ignored - only monitoring new events");
        }
        catch (Exception ex)
        {
            _fileLogger.LogError($"Error skipping to end of log: {ex.Message}");
        }
    }

    private void ReadPresenceFromFile()
    {
        // Teams stores current presence in a settings file
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        
        // Try New Teams settings file
        var newTeamsSettingsPath = Path.Combine(localAppData,
            @"Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\settings.json");
        
        // Try classic Teams desktop-config.json
        var classicSettingsPath = Path.Combine(localAppData, @"Microsoft\Teams\desktop-config.json");
        
        string? settingsPath = null;
        if (File.Exists(newTeamsSettingsPath))
            settingsPath = newTeamsSettingsPath;
        else if (File.Exists(classicSettingsPath))
            settingsPath = classicSettingsPath;

        if (settingsPath != null)
        {
            try
            {
                var content = File.ReadAllText(settingsPath);
                var newStatus = ParsePresenceFromSettings(content);
                if (newStatus != _currentStatus)
                {
                    RaisePresenceChanged(_currentStatus, newStatus);
                    _currentStatus = newStatus;
                }
            }
            catch (Exception ex)
            {
                Log($"Error reading settings: {ex.Message}");
            }
        }
    }

    private TeamsPresenceStatus ParsePresenceFromSettings(string content)
    {
        // Look for presence/availability indicators in settings
        var lowerContent = content.ToLower();
        
        if (lowerContent.Contains("\"availability\":\"available\"") || 
            lowerContent.Contains("\"currentpresence\":\"available\""))
            return TeamsPresenceStatus.Available;
        
        if (lowerContent.Contains("\"availability\":\"busy\"") || 
            lowerContent.Contains("\"currentpresence\":\"busy\""))
            return TeamsPresenceStatus.Busy;
        
        if (lowerContent.Contains("\"availability\":\"dnd\"") || 
            lowerContent.Contains("\"availability\":\"donotdisturb\""))
            return TeamsPresenceStatus.DoNotDisturb;
        
        if (lowerContent.Contains("\"availability\":\"away\""))
            return TeamsPresenceStatus.Away;
        
        if (lowerContent.Contains("\"availability\":\"berightback\""))
            return TeamsPresenceStatus.BeRightBack;
        
        if (lowerContent.Contains("\"availability\":\"offline\""))
            return TeamsPresenceStatus.Offline;

        return _currentStatus; // Keep current if can't parse
    }

    private void OnLogFileChanged(object sender, FileSystemEventArgs e)
    {
        try
        {
            ParseLogUpdates();
        }
        catch (Exception ex)
        {
            Log($"Error parsing log updates: {ex.Message}");
        }
    }

    private void OnPollingTimerElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        try
        {
            _lastPollingTime = DateTime.Now;
            ReadPresenceFromFile();
            CheckWindowTitles();
            
            // Proactively check log file for new content (in case FileSystemWatcher failed silently)
            ParseLogUpdates();
        }
        catch (Exception ex)
        {
            _fileLogger.LogError($"Polling error: {ex.Message}");
            Log($"Polling error: {ex.Message}");
        }
    }

    private void OnWindowMonitorTimerElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        try
        {
            CheckWindowTitles();
        }
        catch (Exception ex)
        {
            _fileLogger.LogError($"Window monitor error: {ex.Message}");
        }
    }

    private void OnHeartbeatTimerElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        try
        {
            var uptime = DateTime.Now - _lastPollingTime;
            var watcherStatus = _logWatcher?.EnableRaisingEvents == true ? "active" : "inactive";
            var folderWatcherStatus = _logFolderWatcher?.EnableRaisingEvents == true ? "active" : "inactive";
            
            _fileLogger.LogTeams($"[HEARTBEAT] Service alive | Watcher: {watcherStatus} | FolderWatcher: {folderWatcherStatus} | " +
                                 $"Teams: {(IsTeamsRunning ? "running" : "stopped")} | Status: {_currentStatus} | " +
                                 $"InCall: {_isInCall} | InMeeting: {_isInMeeting} | Errors: {_watcherErrorCount}");
            
            // If polling hasn't happened recently (more than 5 seconds), something is wrong
            if (uptime.TotalSeconds > 5 && IsMonitoring)
            {
                _fileLogger.LogError($"[HEARTBEAT] WARNING: Last polling was {uptime.TotalSeconds:F1}s ago - timer may have stopped!");
                
                // Try to restart the polling timer
                if (!_pollingTimer.Enabled)
                {
                    _fileLogger.LogTeams("[HEARTBEAT] Attempting to restart polling timer...");
                    _pollingTimer.Start();
                }
            }
        }
        catch (Exception ex)
        {
            _fileLogger.LogError($"Heartbeat error: {ex.Message}");
        }
    }

    private void ParseLogUpdates()
    {
        if (string.IsNullOrEmpty(_teamsLogPath) || !File.Exists(_teamsLogPath))
            return;

        try
        {
            using var fs = new FileStream(_teamsLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            
            // If file was truncated, reset position
            if (fs.Length < _lastLogPosition)
            {
                _lastLogPosition = 0;
            }
            
            fs.Seek(_lastLogPosition, SeekOrigin.Begin);
            
            using var reader = new StreamReader(fs);
            var newContent = reader.ReadToEnd();
            _lastLogPosition = fs.Position;
            
            if (!string.IsNullOrEmpty(newContent))
            {
                AnalyzeLogContent(newContent);
            }
        }
        catch (IOException)
        {
            // File might be locked, will retry on next poll
        }
    }

    private void AnalyzeLogContent(string content)
    {
        var lines = content.Split('\n');
        _fileLogger.LogTeams($"Analyzing {lines.Length} new log lines from Teams (format: {(_isNewTeams ? "new" : "classic")})");
        
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            
            if (_isNewTeams)
            {
                AnalyzeNewTeamsLogLine(line);
            }
            else
            {
                AnalyzeClassicTeamsLogLine(line);
            }
        }
    }

    /// <summary>
    /// Analyze new Teams (MSIX) log format.
    /// Format: {ISO timestamp} {thread} <LEVEL> {module}: {message}
    /// Examples:
    /// - UserPresenceAction: {cloud_context: ..., availability: Busy}
    /// - tags=CallMonitor for call windows
    /// - CallHold, state: Initiated/Confirmed
    /// </summary>
    private void AnalyzeNewTeamsLogLine(string line)
    {
        var lowerLine = line.ToLower();
        
        // Detect presence changes - primary method for new Teams
        // Pattern: UserPresenceAction: {cloud_context: ..., availability: Busy}
        if (lowerLine.Contains("userpresenceaction") && lowerLine.Contains("availability:"))
        {
            var newStatus = ExtractPresenceFromNewTeamsLog(lowerLine);
            if (newStatus != TeamsPresenceStatus.Unknown && newStatus != _currentStatus)
            {
                _fileLogger.LogTeams($"Detected PRESENCE change from new Teams log: {_currentStatus} -> {newStatus}");
                RaisePresenceChanged(_currentStatus, newStatus);
                _currentStatus = newStatus;
            }
        }
        
        // Detect calls/meetings via CallMonitor window appearing/disappearing
        if (lowerLine.Contains("tags=callmonitor"))
        {
            if (lowerLine.Contains("onwebviewcloserequested") || lowerLine.Contains("destroywindow"))
            {
                // Call window closing
                if (_isInCall || _isInMeeting)
                {
                    _fileLogger.LogTeams($"Detected CALL/MEETING END from CallMonitor: {line.Trim().Substring(0, Math.Min(120, line.Trim().Length))}");
                    
                    // Reset UI automation mute/camera tracking
                    _uiAutomationService.ResetCallState();
                    
                    if (_isInCall)
                    {
                        _isInCall = false;
                        _fileLogger.LogEventDetected(TeamsEventType.CallEnded.ToString(), null, null, "NewTeamsLog");
                        RaiseEvent(new TeamsEvent { EventType = TeamsEventType.CallEnded });
                    }
                    if (_isInMeeting)
                    {
                        _isInMeeting = false;
                        _fileLogger.LogEventDetected(TeamsEventType.MeetingEnded.ToString(), null, null, "NewTeamsLog");
                        RaiseEvent(new TeamsEvent { EventType = TeamsEventType.MeetingEnded });
                    }
                }
            }
            else if (lowerLine.Contains("window previously was visible = false") || 
                     lowerLine.Contains("onnrcownerstatechanged"))
            {
                // Call window appearing
                if (!_isInCall && !_isInMeeting)
                {
                    _fileLogger.LogTeams($"Detected CALL/MEETING START from CallMonitor: {line.Trim().Substring(0, Math.Min(120, line.Trim().Length))}");
                    _isInCall = true;
                    
                    // Start UI automation mute/camera tracking
                    _uiAutomationService.NotifyCallStarted();
                    
                    _fileLogger.LogEventDetected(TeamsEventType.IncomingCall.ToString(), null, null, "NewTeamsLog");
                    RaiseEvent(new TeamsEvent { EventType = TeamsEventType.IncomingCall });
                }
            }
        }
        
        // Detect call hold/resume states
        if (lowerLine.Contains("callhold") && lowerLine.Contains("state changed"))
        {
            if (lowerLine.Contains("state: initiated") && !_isInCall)
            {
                _fileLogger.LogTeams($"Detected CALL from CallHold state");
                _isInCall = true;
                
                // Start UI automation mute/camera tracking
                _uiAutomationService.NotifyCallStarted();
                
                _fileLogger.LogEventDetected(TeamsEventType.IncomingCall.ToString(), null, null, "NewTeamsLog");
                RaiseEvent(new TeamsEvent { EventType = TeamsEventType.IncomingCall });
            }
        }
        
        // Detect presenter/screen sharing
        if (lowerLine.Contains("tags=presenter"))
        {
            if (!_isScreenSharing && (lowerLine.Contains("visible = false") || lowerLine.Contains("createwindow")))
            {
                _fileLogger.LogTeams($"Detected SCREEN SHARE from Presenter window");
                _isScreenSharing = true;
                _fileLogger.LogEventDetected(TeamsEventType.ScreenShareStarted.ToString(), null, null, "NewTeamsLog");
                RaiseEvent(new TeamsEvent { EventType = TeamsEventType.ScreenShareStarted });
                UpdatePresence(TeamsPresenceStatus.Presenting);
            }
            else if (_isScreenSharing && lowerLine.Contains("onwebviewcloserequested"))
            {
                _fileLogger.LogTeams($"Detected SCREEN SHARE END from Presenter window");
                _isScreenSharing = false;
                _fileLogger.LogEventDetected(TeamsEventType.ScreenShareEnded.ToString(), null, null, "NewTeamsLog");
                RaiseEvent(new TeamsEvent { EventType = TeamsEventType.ScreenShareEnded });
            }
        }
        
        // Detect meeting join from URL pattern
        if (lowerLine.Contains("blockanonymousmeetingjoinenabled") || lowerLine.Contains("joinmeeting"))
        {
            if (!_isInMeeting)
            {
                _fileLogger.LogTeams($"Detected MEETING from join pattern");
                _isInMeeting = true;
                
                // Start UI automation mute/camera tracking
                _uiAutomationService.NotifyCallStarted();
                
                _fileLogger.LogEventDetected(TeamsEventType.MeetingStarted.ToString(), null, null, "NewTeamsLog");
                RaiseEvent(new TeamsEvent { EventType = TeamsEventType.MeetingStarted });
                UpdatePresence(TeamsPresenceStatus.InAMeeting);
            }
        }
    }

    private TeamsPresenceStatus ExtractPresenceFromNewTeamsLog(string line)
    {
        // Pattern: availability: Busy or availability: Available
        if (line.Contains("availability: busy")) return TeamsPresenceStatus.Busy;
        if (line.Contains("availability: available")) return TeamsPresenceStatus.Available;
        if (line.Contains("availability: donotdisturb") || line.Contains("availability: dnd")) 
            return TeamsPresenceStatus.DoNotDisturb;
        if (line.Contains("availability: away")) return TeamsPresenceStatus.Away;
        if (line.Contains("availability: berightback")) return TeamsPresenceStatus.BeRightBack;
        if (line.Contains("availability: offline")) return TeamsPresenceStatus.Offline;
        
        return TeamsPresenceStatus.Unknown;
    }

    /// <summary>
    /// Analyze classic Teams log format (logs.txt)
    /// </summary>
    private void AnalyzeClassicTeamsLogLine(string line)
    {
        var lowerLine = line.ToLower();
        
        // Detect calls
        if (lowerLine.Contains("call started") || lowerLine.Contains("incoming call") || 
            lowerLine.Contains("startcall"))
        {
            _fileLogger.LogTeams($"Detected CALL pattern in line: {line.Trim().Substring(0, Math.Min(100, line.Trim().Length))}");
            if (!_isInCall)
            {
                _isInCall = true;
                _uiAutomationService.NotifyCallStarted();
                _fileLogger.LogEventDetected(TeamsEventType.IncomingCall.ToString(), null, null, "LogFile");
                RaiseEvent(new TeamsEvent { EventType = TeamsEventType.IncomingCall });
            }
        }
        
        if (lowerLine.Contains("call ended") || lowerLine.Contains("endcall") || 
            lowerLine.Contains("call disconnected"))
        {
            _fileLogger.LogTeams($"Detected CALL ENDED pattern in line: {line.Trim().Substring(0, Math.Min(100, line.Trim().Length))}");
            if (_isInCall)
            {
                _isInCall = false;
                _uiAutomationService.ResetCallState();
                _fileLogger.LogEventDetected(TeamsEventType.CallEnded.ToString(), null, null, "LogFile");
                RaiseEvent(new TeamsEvent { EventType = TeamsEventType.CallEnded });
            }
        }
        
        // Detect meetings
        if (lowerLine.Contains("meeting started") || lowerLine.Contains("joined meeting") ||
            lowerLine.Contains("joinmeeting"))
        {
            _fileLogger.LogTeams($"Detected MEETING pattern in line: {line.Trim().Substring(0, Math.Min(100, line.Trim().Length))}");
            if (!_isInMeeting)
            {
                _isInMeeting = true;
                _uiAutomationService.NotifyCallStarted();
                _fileLogger.LogEventDetected(TeamsEventType.MeetingStarted.ToString(), null, null, "LogFile");
                RaiseEvent(new TeamsEvent { EventType = TeamsEventType.MeetingStarted });
                UpdatePresence(TeamsPresenceStatus.InAMeeting);
            }
        }
        
        if (lowerLine.Contains("meeting ended") || lowerLine.Contains("left meeting") ||
            lowerLine.Contains("leavemeeting"))
        {
            _fileLogger.LogTeams($"Detected MEETING ENDED pattern in line: {line.Trim().Substring(0, Math.Min(100, line.Trim().Length))}");
            if (_isInMeeting)
            {
                _isInMeeting = false;
                _uiAutomationService.ResetCallState();
                _fileLogger.LogEventDetected(TeamsEventType.MeetingEnded.ToString(), null, null, "LogFile");
                RaiseEvent(new TeamsEvent { EventType = TeamsEventType.MeetingEnded });
            }
        }
        
        // Detect screen sharing
        if (lowerLine.Contains("screenshare started") || lowerLine.Contains("sharing screen") ||
            lowerLine.Contains("startscreenshare"))
        {
            _fileLogger.LogTeams($"Detected SCREEN SHARE pattern in line: {line.Trim().Substring(0, Math.Min(100, line.Trim().Length))}");
            if (!_isScreenSharing)
            {
                _isScreenSharing = true;
                _fileLogger.LogEventDetected(TeamsEventType.ScreenShareStarted.ToString(), null, null, "LogFile");
                RaiseEvent(new TeamsEvent { EventType = TeamsEventType.ScreenShareStarted });
                UpdatePresence(TeamsPresenceStatus.Presenting);
            }
        }
        
        if (lowerLine.Contains("screenshare stopped") || lowerLine.Contains("stopped sharing") ||
            lowerLine.Contains("stopscreenshare"))
        {
            _fileLogger.LogTeams($"Detected SCREEN SHARE ENDED pattern in line: {line.Trim().Substring(0, Math.Min(100, line.Trim().Length))}");
            if (_isScreenSharing)
            {
                _isScreenSharing = false;
                _fileLogger.LogEventDetected(TeamsEventType.ScreenShareEnded.ToString(), null, null, "LogFile");
                RaiseEvent(new TeamsEvent { EventType = TeamsEventType.ScreenShareEnded });
            }
        }
        
        // Detect presence changes in logs
        if (lowerLine.Contains("presence changed") || lowerLine.Contains("setpresence"))
        {
            _fileLogger.LogTeams($"Detected PRESENCE pattern in line: {line.Trim().Substring(0, Math.Min(100, line.Trim().Length))}");
            var newStatus = ExtractPresenceFromLogLine(lowerLine);
            if (newStatus != TeamsPresenceStatus.Unknown && newStatus != _currentStatus)
            {
                RaisePresenceChanged(_currentStatus, newStatus);
                _currentStatus = newStatus;
            }
        }
        
        // Detect messages/mentions
        if (lowerLine.Contains("new message") || lowerLine.Contains("receivedmessage"))
        {
            _fileLogger.LogTeams($"Detected MESSAGE pattern in line: {line.Trim().Substring(0, Math.Min(100, line.Trim().Length))}");
            _fileLogger.LogEventDetected(TeamsEventType.NewMessage.ToString(), null, null, "LogFile");
            RaiseEvent(new TeamsEvent { EventType = TeamsEventType.NewMessage });
        }
        
        if (lowerLine.Contains("@mention") || lowerLine.Contains("mentioned you"))
        {
            _fileLogger.LogTeams($"Detected MENTION pattern in line: {line.Trim().Substring(0, Math.Min(100, line.Trim().Length))}");
            _fileLogger.LogEventDetected(TeamsEventType.NewMention.ToString(), null, null, "LogFile");
            RaiseEvent(new TeamsEvent { EventType = TeamsEventType.NewMention });
        }
    }

    private TeamsPresenceStatus ExtractPresenceFromLogLine(string line)
    {
        if (line.Contains("available")) return TeamsPresenceStatus.Available;
        if (line.Contains("busy")) return TeamsPresenceStatus.Busy;
        if (line.Contains("dnd") || line.Contains("donotdisturb")) return TeamsPresenceStatus.DoNotDisturb;
        if (line.Contains("away")) return TeamsPresenceStatus.Away;
        if (line.Contains("berightback")) return TeamsPresenceStatus.BeRightBack;
        if (line.Contains("offline")) return TeamsPresenceStatus.Offline;
        if (line.Contains("inacall")) return TeamsPresenceStatus.InACall;
        if (line.Contains("inameeting")) return TeamsPresenceStatus.InAMeeting;
        if (line.Contains("presenting")) return TeamsPresenceStatus.Presenting;
        
        return TeamsPresenceStatus.Unknown;
    }

    private void CheckWindowTitles()
    {
        try
        {
            var teamsProcesses = System.Diagnostics.Process.GetProcessesByName("ms-teams");
            if (teamsProcesses.Length == 0)
            {
                teamsProcesses = System.Diagnostics.Process.GetProcessesByName("Teams");
            }

            foreach (var process in teamsProcesses)
            {
                try
                {
                    var title = process.MainWindowTitle;
                    if (string.IsNullOrEmpty(title)) continue;
                    
                    var lowerTitle = title.ToLower();
                    
                    // Detect meeting from window title
                    if (lowerTitle.Contains("meeting") || lowerTitle.Contains("call with"))
                    {
                        if (!_isInMeeting && !_isInCall)
                        {
                            _fileLogger.LogTeams($"Detected MEETING from window title: {title}");
                            _isInMeeting = true;
                            _uiAutomationService.NotifyCallStarted();
                            _fileLogger.LogEventDetected(TeamsEventType.MeetingStarted.ToString(), null, null, "WindowTitle");
                            RaiseEvent(new TeamsEvent { EventType = TeamsEventType.MeetingStarted });
                            UpdatePresence(TeamsPresenceStatus.InAMeeting);
                        }
                    }
                    
                    // Detect screen sharing from window title
                    if (lowerTitle.Contains("presenting") || lowerTitle.Contains("sharing"))
                    {
                        if (!_isScreenSharing)
                        {
                            _fileLogger.LogTeams($"Detected SCREEN SHARE from window title: {title}");
                            _isScreenSharing = true;
                            _fileLogger.LogEventDetected(TeamsEventType.ScreenShareStarted.ToString(), null, null, "WindowTitle");
                            RaiseEvent(new TeamsEvent { EventType = TeamsEventType.ScreenShareStarted });
                            UpdatePresence(TeamsPresenceStatus.Presenting);
                        }
                    }
                }
                catch
                {
                    // Process might have exited
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            _fileLogger.LogError($"Window title check error: {ex.Message}");
            Log($"Window title check error: {ex.Message}");
        }
    }

    private static bool IsTeamsProcessRunning()
    {
        var processes = System.Diagnostics.Process.GetProcessesByName("ms-teams");
        if (processes.Length > 0)
        {
            foreach (var p in processes) p.Dispose();
            return true;
        }
        
        processes = System.Diagnostics.Process.GetProcessesByName("Teams");
        if (processes.Length > 0)
        {
            foreach (var p in processes) p.Dispose();
            return true;
        }
        
        return false;
    }

    private void UpdatePresence(TeamsPresenceStatus newStatus)
    {
        if (newStatus != _currentStatus)
        {
            RaisePresenceChanged(_currentStatus, newStatus);
            _currentStatus = newStatus;
        }
    }

    private void RaisePresenceChanged(TeamsPresenceStatus oldStatus, TeamsPresenceStatus newStatus)
    {
        var teamsEvent = new TeamsEvent
        {
            EventType = TeamsEventType.PresenceChanged,
            OldStatus = oldStatus,
            NewStatus = newStatus
        };
        
        _fileLogger.LogEventDetected(
            TeamsEventType.PresenceChanged.ToString(),
            oldStatus.ToString(),
            newStatus.ToString(),
            "PresenceFile");
        
        RaiseEvent(teamsEvent);
    }

    private void RaiseEvent(TeamsEvent teamsEvent)
    {
        _fileLogger.LogEvent($"Raising event: {teamsEvent.EventType} at {teamsEvent.Timestamp:HH:mm:ss.fff}");
        
        EventDetected?.Invoke(this, teamsEvent);
        Log($"Event: {teamsEvent}");
        
        // Process rules
        ProcessRules(teamsEvent);
    }

    private async void ProcessRules(TeamsEvent teamsEvent)
    {
        var rules = _configService.Configuration.Rules.ToList(); // Create a snapshot to avoid modification during iteration
        
        _fileLogger.LogRule($">>> Processing {rules.Count} rules for event: {teamsEvent.EventType} <<<");
        Log($"Processing {rules.Count} rules for event: {teamsEvent.EventType}");
        
        foreach (var rule in rules)
        {
            var matches = rule.Matches(teamsEvent);
            var canTrigger = rule.CanTrigger();
            
            // Create detailed event description for logging
            var eventDetails = teamsEvent.EventType == TeamsEventType.PresenceChanged
                ? $"{teamsEvent.EventType}: {teamsEvent.OldStatus} -> {teamsEvent.NewStatus}"
                : teamsEvent.EventType.ToString();
            
            _fileLogger.LogRuleProcessing(
                rule.Name,
                matches,
                canTrigger,
                rule.LastTriggeredAt,
                rule.CooldownSeconds,
                eventDetails);
            
            Log($"Rule '{rule.Name}': Matches={matches}, CanTrigger={canTrigger}, LastTriggered={rule.LastTriggeredAt?.ToString("HH:mm:ss") ?? "never"}, Cooldown={rule.CooldownSeconds}s");
            
            if (matches && canTrigger)
            {
                _fileLogger.LogRule($"*** TRIGGERING RULE: {rule.Name} ***");
                Log($"Rule triggered: {rule.Name}");
                
                var previousTriggerTime = rule.LastTriggeredAt;
                rule.LastTriggeredAt = DateTime.Now;
                rule.TriggerCount++;
                
                _fileLogger.LogRule($"Updated LastTriggeredAt from {previousTriggerTime?.ToString("HH:mm:ss.fff") ?? "null"} to {rule.LastTriggeredAt:HH:mm:ss.fff}");
                
                // Save the updated rule state
                _configService.Save();
                _fileLogger.LogRule("Rule state saved to configuration");
                
                try
                {
                    _fileLogger.LogAction($"Executing action for rule '{rule.Name}': Type={rule.Action.ActionType}");
                    var result = await _actionExecutor.ExecuteAsync(rule.Action);
                    
                    _fileLogger.LogActionExecution(
                        rule.Name,
                        rule.Action.ActionType.ToString(),
                        GetActionDetails(rule.Action),
                        result.Success,
                        result.Message);
                }
                catch (Exception ex)
                {
                    _fileLogger.LogError($"Error executing action for rule '{rule.Name}': {ex.Message}");
                    Log($"Error executing action for rule '{rule.Name}': {ex.Message}");
                }
            }
        }
        
        _fileLogger.LogRule($"<<< Finished processing rules for event: {teamsEvent.EventType} >>>");
    }

    private static string GetActionDetails(EventAction action)
    {
        return action.ActionType switch
        {
            ActionType.ExecuteFile => $"File: {action.FilePath}, Args: {action.Arguments}",
            ActionType.SimulateHotkey => $"Hotkey: {action.Hotkey}",
            ActionType.RunCommand => $"Command: {action.Command}",
            ActionType.PlaySound => $"Sound: {action.SoundFilePath}",
            _ => "Unknown"
        };
    }

    /// <summary>
    /// Handler for events detected by UI Automation (mute/camera state changes)
    /// </summary>
    private void OnUIAutomationEventDetected(object? sender, TeamsEvent teamsEvent)
    {
        _fileLogger.LogTeams($"UI Automation detected event: {teamsEvent.EventType}");
        RaiseEvent(teamsEvent);
    }

    private void Log(string message)
    {
        var logEntry = $"[{DateTime.Now:HH:mm:ss}] {message}";
        _fileLogger.LogInfo(message);
        LogMessage?.Invoke(this, logEntry);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        
        StopMonitoring();
        
        _logWatcher?.Dispose();
        _logFolderWatcher?.Dispose();
        _pollingTimer.Dispose();
        _windowMonitorTimer.Dispose();
        _heartbeatTimer.Dispose();
        _uiAutomationService.Dispose();
    }
}
