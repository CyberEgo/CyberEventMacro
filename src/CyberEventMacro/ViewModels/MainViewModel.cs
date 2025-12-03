using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Newtonsoft.Json;
using CyberEventMacro.Models;
using CyberEventMacro.Services;

namespace CyberEventMacro.ViewModels;

public class MainViewModel : INotifyPropertyChanged
{
    private readonly ConfigurationService _configService;
    private readonly TeamsEventService _teamsEventService;
    private readonly FileLoggerService _fileLogger;
    
    private bool _isMonitoring;
    private string _currentPresence = "Unknown";
    private bool _isTeamsRunning;
    private EventRule? _selectedRule;
    private string _statusMessage = "Ready";
    private bool _isFileLoggingEnabled = true;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<EventRule> Rules { get; }
    public ObservableCollection<string> EventLog { get; }
    public AppSettings Settings => _configService.Configuration.Settings;

    public bool IsMonitoring
    {
        get => _isMonitoring;
        set
        {
            _isMonitoring = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MonitoringButtonText));
        }
    }

    public string CurrentPresence
    {
        get => _currentPresence;
        set
        {
            _currentPresence = value;
            OnPropertyChanged();
        }
    }

    public bool IsTeamsRunning
    {
        get => _isTeamsRunning;
        set
        {
            _isTeamsRunning = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TeamsStatusText));
        }
    }

    public EventRule? SelectedRule
    {
        get => _selectedRule;
        set
        {
            _selectedRule = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedRule));
        }
    }

    public bool IsFileLoggingEnabled
    {
        get => _isFileLoggingEnabled;
        set
        {
            _isFileLoggingEnabled = value;
            _fileLogger.IsEnabled = value;
            OnPropertyChanged();
        }
    }

    public string LogFilePath => _fileLogger.LogFilePath;

    public bool HasSelectedRule => SelectedRule != null;
    public string MonitoringButtonText => IsMonitoring ? "Stop Monitoring" : "Start Monitoring";
    public string TeamsStatusText => IsTeamsRunning ? "Teams Running" : "Teams Not Running";

    public string StatusMessage
    {
        get => _statusMessage;
        set
        {
            _statusMessage = value;
            OnPropertyChanged();
        }
    }

    public MainViewModel()
    {
        _fileLogger = new FileLoggerService();
        _configService = new ConfigurationService();
        _teamsEventService = new TeamsEventService(_configService, _fileLogger);
        
        _fileLogger.LogInfo("MainViewModel initialized");
        
        Rules = new ObservableCollection<EventRule>(_configService.Configuration.Rules);
        EventLog = new ObservableCollection<string>();
        
        // Subscribe to events
        _teamsEventService.EventDetected += OnEventDetected;
        _teamsEventService.LogMessage += OnLogMessage;
        
        // Update Teams status periodically
        var statusTimer = new System.Timers.Timer(5000);
        statusTimer.Elapsed += (s, e) =>
        {
            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                IsTeamsRunning = _teamsEventService.IsTeamsRunning;
                CurrentPresence = _teamsEventService.CurrentStatus.ToString();
            });
        };
        statusTimer.Start();
        
        // Initial status check
        IsTeamsRunning = _teamsEventService.IsTeamsRunning;
        
        // Cleanup old logs
        _fileLogger.CleanupOldLogs(7);
        
        // Auto-start monitoring
        ToggleMonitoring();
    }

    public void ToggleMonitoring()
    {
        if (IsMonitoring)
        {
            _teamsEventService.StopMonitoring();
            StatusMessage = "Monitoring stopped";
        }
        else
        {
            _teamsEventService.StartMonitoring();
            StatusMessage = "Monitoring started";
        }
        IsMonitoring = _teamsEventService.IsMonitoring;
    }

    public void AddRule(EventRule rule)
    {
        _configService.AddRule(rule);
        Rules.Add(rule);
        StatusMessage = $"Rule '{rule.Name}' added";
    }

    public void UpdateRule(EventRule rule)
    {
        _configService.UpdateRule(rule);
        var index = Rules.ToList().FindIndex(r => r.Id == rule.Id);
        if (index >= 0)
        {
            Rules[index] = rule;
        }
        StatusMessage = $"Rule '{rule.Name}' updated";
    }

    public void RemoveRule(EventRule rule)
    {
        _configService.RemoveRule(rule.Id);
        Rules.Remove(rule);
        StatusMessage = $"Rule '{rule.Name}' removed";
    }

    public void ToggleRuleEnabled(EventRule rule)
    {
        rule.IsEnabled = !rule.IsEnabled;
        _configService.UpdateRule(rule);
        StatusMessage = $"Rule '{rule.Name}' {(rule.IsEnabled ? "enabled" : "disabled")}";
    }

    public void SaveSettings()
    {
        _configService.UpdateSettings(Settings);
        StatusMessage = "Settings saved";
    }

    public void ClearLog()
    {
        EventLog.Clear();
    }

    public void AddLogEntry(string message)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            if (Settings.LogEvents)
            {
                var logEntry = $"[{DateTime.Now:HH:mm:ss}] {message}";
                EventLog.Insert(0, logEntry);
                
                while (EventLog.Count > Settings.MaxLogEntries)
                {
                    EventLog.RemoveAt(EventLog.Count - 1);
                }
            }
        });
    }

    public string ExportRules()
    {
        var exportData = new RulesExportData
        {
            ExportedAt = DateTime.Now,
            Version = "1.0",
            Rules = _configService.Configuration.Rules.ToList()
        };
        
        return JsonConvert.SerializeObject(exportData, Formatting.Indented);
    }

    public (int imported, int skipped, string message) ImportRules(string json, bool replaceExisting = false)
    {
        try
        {
            var importData = JsonConvert.DeserializeObject<RulesExportData>(json);
            if (importData?.Rules == null || importData.Rules.Count == 0)
            {
                return (0, 0, "No rules found in import file");
            }

            int imported = 0;
            int skipped = 0;

            if (replaceExisting)
            {
                // Clear existing rules
                foreach (var rule in _configService.Configuration.Rules.ToList())
                {
                    _configService.RemoveRule(rule.Id);
                }
                Rules.Clear();
            }

            foreach (var rule in importData.Rules)
            {
                // Check if rule with same ID already exists
                var existingRule = _configService.Configuration.Rules.FirstOrDefault(r => r.Id == rule.Id);
                if (existingRule != null && !replaceExisting)
                {
                    // Generate new ID to avoid conflict
                    rule.Id = Guid.NewGuid().ToString();
                }

                // Check if rule with same name already exists (when not replacing)
                if (!replaceExisting)
                {
                    var sameNameRule = _configService.Configuration.Rules.FirstOrDefault(r => r.Name == rule.Name);
                    if (sameNameRule != null)
                    {
                        rule.Name = $"{rule.Name} (Imported)";
                    }
                }

                // Reset runtime state
                rule.LastTriggeredAt = null;
                rule.TriggerCount = 0;
                rule.CreatedAt = DateTime.Now;

                _configService.AddRule(rule);
                Rules.Add(rule);
                imported++;
            }

            StatusMessage = $"Imported {imported} rule(s)";
            return (imported, skipped, $"Successfully imported {imported} rule(s)");
        }
        catch (JsonException ex)
        {
            return (0, 0, $"Invalid JSON format: {ex.Message}");
        }
        catch (Exception ex)
        {
            return (0, 0, $"Import failed: {ex.Message}");
        }
    }

    public async Task<ActionExecutionResult> TestRuleAsync(EventRule rule)
    {
        var logEntry = $"[{DateTime.Now:HH:mm:ss}] Testing rule: {rule.Name}";
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            EventLog.Insert(0, logEntry);
        });

        var actionExecutor = new ActionExecutorService();
        var result = await actionExecutor.ExecuteAsync(rule.Action);

        var resultLog = $"[{DateTime.Now:HH:mm:ss}] Test result: {(result.Success ? "Success" : "Failed")} - {result.Message}";
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            EventLog.Insert(0, resultLog);
            StatusMessage = result.Success ? $"Test passed: {rule.Name}" : $"Test failed: {rule.Name}";
        });

        return result;
    }

    private void OnEventDetected(object? sender, TeamsEvent e)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            CurrentPresence = _teamsEventService.CurrentStatus.ToString();
            
            var logEntry = $"[{e.Timestamp:HH:mm:ss}] {e}";
            EventLog.Insert(0, logEntry);
            
            // Trim log if too large
            while (EventLog.Count > Settings.MaxLogEntries)
            {
                EventLog.RemoveAt(EventLog.Count - 1);
            }
        });
    }

    private void OnLogMessage(object? sender, string message)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            if (Settings.LogEvents)
            {
                EventLog.Insert(0, message);
                
                while (EventLog.Count > Settings.MaxLogEntries)
                {
                    EventLog.RemoveAt(EventLog.Count - 1);
                }
            }
        });
    }

    public void Cleanup()
    {
        _fileLogger.LogInfo("Application cleanup started");
        _teamsEventService.Dispose();
        _configService.Save();
        _fileLogger.Dispose();
    }

    public void OpenLogFolder()
    {
        try
        {
            var logDir = Path.GetDirectoryName(_fileLogger.LogFilePath);
            if (!string.IsNullOrEmpty(logDir) && Directory.Exists(logDir))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = logDir,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to open log folder: {ex.Message}";
        }
    }

    public void OpenCurrentLogFile()
    {
        try
        {
            if (File.Exists(_fileLogger.LogFilePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = _fileLogger.LogFilePath,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to open log file: {ex.Message}";
        }
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
