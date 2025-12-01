namespace CyberEventMacro.Models;

/// <summary>
/// Represents the different types of Teams events that can be monitored
/// </summary>
public enum TeamsEventType
{
    PresenceChanged,
    IncomingCall,
    CallEnded,
    MeetingStarted,
    MeetingEnded,
    NewMessage,
    NewMention,
    ScreenShareStarted,
    ScreenShareEnded,
    CameraOn,
    CameraOff,
    MicrophoneOn,
    MicrophoneOff
}

/// <summary>
/// Represents Teams presence/availability status
/// </summary>
public enum TeamsPresenceStatus
{
    Unknown,
    Available,
    Busy,
    DoNotDisturb,
    BeRightBack,
    Away,
    Offline,
    InACall,
    InAMeeting,
    Presenting,
    Focusing,
    OutOfOffice
}

/// <summary>
/// Represents a Teams event with associated data
/// </summary>
public class TeamsEvent
{
    public TeamsEventType EventType { get; set; }
    public TeamsPresenceStatus? NewStatus { get; set; }
    public TeamsPresenceStatus? OldStatus { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string? AdditionalInfo { get; set; }

    public override string ToString()
    {
        return EventType switch
        {
            TeamsEventType.PresenceChanged => $"Presence: {OldStatus} → {NewStatus}",
            _ => EventType.ToString()
        };
    }
}
