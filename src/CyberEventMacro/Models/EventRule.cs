namespace CyberEventMacro.Models;

/// <summary>
/// Data structure for exporting/importing rules
/// </summary>
public class RulesExportData
{
    public DateTime ExportedAt { get; set; }
    public string Version { get; set; } = "1.0";
    public List<EventRule> Rules { get; set; } = new();
}

/// <summary>
/// Represents a trigger condition for an event rule
/// </summary>
public class EventTrigger
{
    public TeamsEventType EventType { get; set; }
    
    // For presence changes
    public TeamsPresenceStatus? FromStatus { get; set; }
    public TeamsPresenceStatus? ToStatus { get; set; }
    
    // Match any status if null
    public bool MatchAnyFromStatus => FromStatus == null;
    public bool MatchAnyToStatus => ToStatus == null;

    public string GetTriggerDescription()
    {
        if (EventType == TeamsEventType.PresenceChanged)
        {
            var from = FromStatus?.ToString() ?? "Any";
            var to = ToStatus?.ToString() ?? "Any";
            return $"When presence changes from {from} to {to}";
        }
        
        return $"When {FormatEventType(EventType)}";
    }

    private static string FormatEventType(TeamsEventType eventType)
    {
        return eventType switch
        {
            TeamsEventType.IncomingCall => "receiving an incoming call",
            TeamsEventType.CallEnded => "a call ends",
            TeamsEventType.MeetingStarted => "a meeting starts",
            TeamsEventType.MeetingEnded => "a meeting ends",
            TeamsEventType.NewMessage => "receiving a new message",
            TeamsEventType.NewMention => "being mentioned",
            TeamsEventType.ScreenShareStarted => "screen sharing starts",
            TeamsEventType.ScreenShareEnded => "screen sharing ends",
            TeamsEventType.CameraOn => "camera turns on",
            TeamsEventType.CameraOff => "camera turns off",
            TeamsEventType.MicrophoneOn => "microphone unmutes",
            TeamsEventType.MicrophoneOff => "microphone mutes",
            _ => eventType.ToString()
        };
    }
}

/// <summary>
/// Represents a complete event rule with trigger and action
/// </summary>
public class EventRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public EventTrigger Trigger { get; set; } = new();
    public EventAction Action { get; set; } = new();
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? LastTriggeredAt { get; set; }
    public int TriggerCount { get; set; }
    
    // Cooldown to prevent rapid repeated triggers
    public int CooldownSeconds { get; set; } = 1;
    
    // If true, the cooldown is ignored and the rule can trigger immediately
    public bool IgnoreCooldown { get; set; } = false;

    public bool CanTrigger()
    {
        if (!IsEnabled) return false;
        if (!Action.IsEnabled) return false;
        
        if (!IgnoreCooldown && LastTriggeredAt.HasValue)
        {
            var elapsed = DateTime.Now - LastTriggeredAt.Value;
            if (elapsed.TotalSeconds < CooldownSeconds)
                return false;
        }
        
        return true;
    }

    public bool Matches(TeamsEvent teamsEvent)
    {
        if (Trigger.EventType != teamsEvent.EventType)
            return false;

        if (teamsEvent.EventType == TeamsEventType.PresenceChanged)
        {
            if (!Trigger.MatchAnyFromStatus && Trigger.FromStatus != teamsEvent.OldStatus)
                return false;
            
            if (!Trigger.MatchAnyToStatus && Trigger.ToStatus != teamsEvent.NewStatus)
                return false;
        }

        return true;
    }
}
