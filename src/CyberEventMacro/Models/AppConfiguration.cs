namespace CyberEventMacro.Models;

/// <summary>
/// Application settings
/// </summary>
public class AppSettings
{
    public bool StartMinimized { get; set; } = false;
    public bool MinimizeToTray { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public bool ShowNotifications { get; set; } = true;
    public int PollingIntervalMs { get; set; } = 1000;
    public bool LogEvents { get; set; } = true;
    public int MaxLogEntries { get; set; } = 500;
    public string? TeamsLogPath { get; set; }
}

/// <summary>
/// Complete application configuration
/// </summary>
public class AppConfiguration
{
    public AppSettings Settings { get; set; } = new();
    public List<EventRule> Rules { get; set; } = new();
}
