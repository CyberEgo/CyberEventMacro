using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using CyberEventMacro.Models;

namespace CyberEventMacro.ViewModels;

public class RuleEditorViewModel : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private string _description = string.Empty;
    private bool _isEnabled = true;
    private TeamsEventType _selectedEventType = TeamsEventType.PresenceChanged;
    private TeamsPresenceStatus? _fromStatus;
    private TeamsPresenceStatus? _toStatus;
    private ActionType _selectedActionType = ActionType.SimulateHotkey;
    private string _filePath = string.Empty;
    private string _arguments = string.Empty;
    private bool _runAsAdmin;
    private bool _waitForExit;
    private string _hotkeyText = string.Empty;
    private int _hotkeyDelayMs = 100;
    private string _command = string.Empty;
    private bool _hideCommandWindow = true;
    private string _soundFilePath = string.Empty;
    private int _cooldownSeconds = 5;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<TeamsEventType> EventTypes { get; }
    public ObservableCollection<TeamsPresenceStatus?> PresenceStatuses { get; }
    public ObservableCollection<ActionType> ActionTypes { get; }

    public string Name
    {
        get => _name;
        set { _name = value; OnPropertyChanged(); }
    }

    public string Description
    {
        get => _description;
        set { _description = value; OnPropertyChanged(); }
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set { _isEnabled = value; OnPropertyChanged(); }
    }

    public TeamsEventType SelectedEventType
    {
        get => _selectedEventType;
        set 
        { 
            _selectedEventType = value; 
            OnPropertyChanged(); 
            OnPropertyChanged(nameof(IsPresenceEvent));
        }
    }

    public bool IsPresenceEvent => SelectedEventType == TeamsEventType.PresenceChanged;

    public TeamsPresenceStatus? FromStatus
    {
        get => _fromStatus;
        set { _fromStatus = value; OnPropertyChanged(); }
    }

    public TeamsPresenceStatus? ToStatus
    {
        get => _toStatus;
        set { _toStatus = value; OnPropertyChanged(); }
    }

    public ActionType SelectedActionType
    {
        get => _selectedActionType;
        set 
        { 
            _selectedActionType = value; 
            OnPropertyChanged(); 
            OnPropertyChanged(nameof(IsExecuteFileAction));
            OnPropertyChanged(nameof(IsHotkeyAction));
            OnPropertyChanged(nameof(IsCommandAction));
            OnPropertyChanged(nameof(IsSoundAction));
        }
    }

    public bool IsExecuteFileAction => SelectedActionType == ActionType.ExecuteFile;
    public bool IsHotkeyAction => SelectedActionType == ActionType.SimulateHotkey;
    public bool IsCommandAction => SelectedActionType == ActionType.RunCommand;
    public bool IsSoundAction => SelectedActionType == ActionType.PlaySound;

    public string FilePath
    {
        get => _filePath;
        set { _filePath = value; OnPropertyChanged(); }
    }

    public string Arguments
    {
        get => _arguments;
        set { _arguments = value; OnPropertyChanged(); }
    }

    public bool RunAsAdmin
    {
        get => _runAsAdmin;
        set { _runAsAdmin = value; OnPropertyChanged(); }
    }

    public bool WaitForExit
    {
        get => _waitForExit;
        set { _waitForExit = value; OnPropertyChanged(); }
    }

    public string HotkeyText
    {
        get => _hotkeyText;
        set { _hotkeyText = value; OnPropertyChanged(); }
    }

    public int HotkeyDelayMs
    {
        get => _hotkeyDelayMs;
        set { _hotkeyDelayMs = value; OnPropertyChanged(); }
    }

    public string Command
    {
        get => _command;
        set { _command = value; OnPropertyChanged(); }
    }

    public bool HideCommandWindow
    {
        get => _hideCommandWindow;
        set { _hideCommandWindow = value; OnPropertyChanged(); }
    }

    public string SoundFilePath
    {
        get => _soundFilePath;
        set { _soundFilePath = value; OnPropertyChanged(); }
    }

    public int CooldownSeconds
    {
        get => _cooldownSeconds;
        set { _cooldownSeconds = value; OnPropertyChanged(); }
    }

    public RuleEditorViewModel()
    {
        EventTypes = new ObservableCollection<TeamsEventType>(Enum.GetValues<TeamsEventType>());
        
        var statuses = new List<TeamsPresenceStatus?> { null };
        statuses.AddRange(Enum.GetValues<TeamsPresenceStatus>().Cast<TeamsPresenceStatus?>());
        PresenceStatuses = new ObservableCollection<TeamsPresenceStatus?>(statuses);
        
        ActionTypes = new ObservableCollection<ActionType>(Enum.GetValues<ActionType>());
    }

    public void LoadFromRule(EventRule rule)
    {
        Name = rule.Name;
        Description = rule.Description;
        IsEnabled = rule.IsEnabled;
        CooldownSeconds = rule.CooldownSeconds;
        
        SelectedEventType = rule.Trigger.EventType;
        FromStatus = rule.Trigger.FromStatus;
        ToStatus = rule.Trigger.ToStatus;
        
        SelectedActionType = rule.Action.ActionType;
        FilePath = rule.Action.FilePath ?? string.Empty;
        Arguments = rule.Action.Arguments ?? string.Empty;
        RunAsAdmin = rule.Action.RunAsAdmin;
        WaitForExit = rule.Action.WaitForExit;
        HotkeyText = rule.Action.Hotkey?.ToString() ?? string.Empty;
        HotkeyDelayMs = rule.Action.HotkeyDelayMs;
        Command = rule.Action.Command ?? string.Empty;
        HideCommandWindow = rule.Action.HideCommandWindow;
        SoundFilePath = rule.Action.SoundFilePath ?? string.Empty;
    }

    public EventRule ToRule(string? existingId = null)
    {
        return new EventRule
        {
            Id = existingId ?? Guid.NewGuid().ToString(),
            Name = Name,
            Description = Description,
            IsEnabled = IsEnabled,
            CooldownSeconds = CooldownSeconds,
            Trigger = new EventTrigger
            {
                EventType = SelectedEventType,
                FromStatus = FromStatus,
                ToStatus = ToStatus
            },
            Action = new EventAction
            {
                Name = Name,
                IsEnabled = true,
                ActionType = SelectedActionType,
                FilePath = IsExecuteFileAction ? FilePath : null,
                Arguments = IsExecuteFileAction ? Arguments : null,
                RunAsAdmin = RunAsAdmin,
                WaitForExit = WaitForExit,
                Hotkey = IsHotkeyAction ? HotkeyDefinition.Parse(HotkeyText) : null,
                HotkeyDelayMs = HotkeyDelayMs,
                Command = IsCommandAction ? Command : null,
                HideCommandWindow = HideCommandWindow,
                SoundFilePath = IsSoundAction ? SoundFilePath : null
            }
        };
    }

    public bool Validate(out string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            errorMessage = "Please enter a rule name.";
            return false;
        }

        switch (SelectedActionType)
        {
            case ActionType.ExecuteFile:
                if (string.IsNullOrWhiteSpace(FilePath))
                {
                    errorMessage = "Please specify a file to execute.";
                    return false;
                }
                break;
            case ActionType.SimulateHotkey:
                if (string.IsNullOrWhiteSpace(HotkeyText))
                {
                    errorMessage = "Please specify a hotkey (e.g., Ctrl+Alt+M).";
                    return false;
                }
                break;
            case ActionType.RunCommand:
                if (string.IsNullOrWhiteSpace(Command))
                {
                    errorMessage = "Please specify a command to run.";
                    return false;
                }
                break;
            case ActionType.PlaySound:
                if (string.IsNullOrWhiteSpace(SoundFilePath))
                {
                    errorMessage = "Please specify a sound file.";
                    return false;
                }
                break;
        }

        errorMessage = string.Empty;
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
