using System.IO;
using Newtonsoft.Json;
using CyberEventMacro.Models;

namespace CyberEventMacro.Services;

/// <summary>
/// Service for loading and saving application configuration
/// </summary>
public class ConfigurationService
{
    private readonly string _configPath;
    private AppConfiguration _configuration;
    private readonly object _lock = new();

    public event EventHandler? ConfigurationChanged;

    public AppConfiguration Configuration
    {
        get
        {
            lock (_lock)
            {
                return _configuration;
            }
        }
    }

    public ConfigurationService()
    {
        var appDataPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CyberEventMacro");
        
        Directory.CreateDirectory(appDataPath);
        _configPath = Path.Combine(appDataPath, "config.json");
        
        _configuration = Load();
    }

    public AppConfiguration Load()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var json = File.ReadAllText(_configPath);
                var config = JsonConvert.DeserializeObject<AppConfiguration>(json);
                if (config != null)
                {
                    _configuration = config;
                    return config;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error loading configuration: {ex.Message}");
        }

        // Return default configuration
        _configuration = CreateDefaultConfiguration();
        return _configuration;
    }

    public void Save()
    {
        try
        {
            lock (_lock)
            {
                var json = JsonConvert.SerializeObject(_configuration, Formatting.Indented);
                File.WriteAllText(_configPath, json);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error saving configuration: {ex.Message}");
        }
    }

    public void UpdateConfiguration(Action<AppConfiguration> updateAction)
    {
        lock (_lock)
        {
            updateAction(_configuration);
        }
        Save();
        ConfigurationChanged?.Invoke(this, EventArgs.Empty);
    }

    public void AddRule(EventRule rule)
    {
        UpdateConfiguration(config => config.Rules.Add(rule));
    }

    public void UpdateRule(EventRule rule)
    {
        UpdateConfiguration(config =>
        {
            var index = config.Rules.FindIndex(r => r.Id == rule.Id);
            if (index >= 0)
            {
                // Preserve runtime state (LastTriggeredAt, TriggerCount) from the existing rule
                var existingRule = config.Rules[index];
                rule.LastTriggeredAt = existingRule.LastTriggeredAt;
                rule.TriggerCount = existingRule.TriggerCount;
                
                config.Rules[index] = rule;
            }
        });
    }

    public void RemoveRule(string ruleId)
    {
        UpdateConfiguration(config =>
        {
            config.Rules.RemoveAll(r => r.Id == ruleId);
        });
    }

    public void UpdateSettings(AppSettings settings)
    {
        UpdateConfiguration(config => config.Settings = settings);
    }

    private static AppConfiguration CreateDefaultConfiguration()
    {
        return new AppConfiguration
        {
            Settings = new AppSettings
            {
                StartMinimized = false,
                MinimizeToTray = true,
                ShowNotifications = true,
                PollingIntervalMs = 1000,
                LogEvents = true
            },
            Rules = new List<EventRule>
            {
                // Example rule: When joining a meeting, mute system sounds
                new EventRule
                {
                    Name = "Meeting Started - Example",
                    Description = "Example rule that triggers when a meeting starts",
                    IsEnabled = false,
                    Trigger = new EventTrigger
                    {
                        EventType = TeamsEventType.PresenceChanged,
                        ToStatus = TeamsPresenceStatus.InAMeeting
                    },
                    Action = new EventAction
                    {
                        Name = "Example Action",
                        ActionType = ActionType.SimulateHotkey,
                        Hotkey = new HotkeyDefinition { Ctrl = true, Alt = true, Key = "M" }
                    }
                }
            }
        };
    }
}
