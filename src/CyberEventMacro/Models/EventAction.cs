using System.IO;

namespace CyberEventMacro.Models;

/// <summary>
/// Represents the type of action to execute when an event occurs
/// </summary>
public enum ActionType
{
    ExecuteFile,
    SimulateHotkey,
    RunCommand,
    PlaySound
}

/// <summary>
/// Represents a single key in a hotkey combination
/// </summary>
public class HotkeyDefinition
{
    public bool Ctrl { get; set; }
    public bool Alt { get; set; }
    public bool Shift { get; set; }
    public bool Win { get; set; }
    public string Key { get; set; } = string.Empty;

    public override string ToString()
    {
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        if (Win) parts.Add("Win");
        if (!string.IsNullOrEmpty(Key)) parts.Add(Key);
        return string.Join(" + ", parts);
    }

    public static HotkeyDefinition Parse(string hotkeyString)
    {
        var definition = new HotkeyDefinition();
        var parts = hotkeyString.Split('+').Select(p => p.Trim().ToUpper()).ToList();

        foreach (var part in parts)
        {
            switch (part)
            {
                case "CTRL":
                case "CONTROL":
                    definition.Ctrl = true;
                    break;
                case "ALT":
                    definition.Alt = true;
                    break;
                case "SHIFT":
                    definition.Shift = true;
                    break;
                case "WIN":
                case "WINDOWS":
                    definition.Win = true;
                    break;
                default:
                    definition.Key = part;
                    break;
            }
        }

        return definition;
    }
}

/// <summary>
/// Represents an action to be executed when a trigger condition is met
/// </summary>
public class EventAction
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public ActionType ActionType { get; set; }
    
    // For ExecuteFile
    public string? FilePath { get; set; }
    public string? Arguments { get; set; }
    public bool RunAsAdmin { get; set; }
    public bool WaitForExit { get; set; }
    
    // For SimulateHotkey
    public HotkeyDefinition? Hotkey { get; set; }
    public int HotkeyDelayMs { get; set; } = 100;
    
    // For RunCommand
    public string? Command { get; set; }
    public bool HideCommandWindow { get; set; } = true;
    
    // For PlaySound
    public string? SoundFilePath { get; set; }

    public string GetActionDescription()
    {
        return ActionType switch
        {
            ActionType.ExecuteFile => $"Run: {Path.GetFileName(FilePath)}",
            ActionType.SimulateHotkey => $"Hotkey: {Hotkey}",
            ActionType.RunCommand => $"Command: {Command?.Substring(0, Math.Min(30, Command?.Length ?? 0))}...",
            ActionType.PlaySound => $"Sound: {Path.GetFileName(SoundFilePath)}",
            _ => "Unknown"
        };
    }
}
