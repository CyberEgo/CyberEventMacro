using System.Runtime.InteropServices;
using System.Text;
using CyberEventMacro.Models;
using System.Windows.Automation;

namespace CyberEventMacro.Services;

/// <summary>
/// Monitors Teams UI state using Windows Accessibility/UI Automation.
/// This service detects mute/unmute and camera on/off states by monitoring
/// the Teams window UI elements, since these states are not logged.
/// 
/// The new Teams (MSIX) uses WebView2 which requires UI Automation to read
/// accessible names of buttons. This service polls the accessibility tree
/// to detect mute/camera button states.
/// </summary>
public class TeamsUIAutomationService : IDisposable
{
    private readonly FileLoggerService _fileLogger;
    private readonly System.Timers.Timer _uiMonitorTimer;
    private bool _disposed;
    
    // Track current states
    private bool _isMuted = false;
    private bool _isCameraOn = false;
    private bool _isInCall = false;
    
    public event EventHandler<TeamsEvent>? UIEventDetected;
    public bool IsMonitoring { get; private set; }
    
    public bool IsMuted => _isMuted;
    public bool IsCameraOn => _isCameraOn;

    public TeamsUIAutomationService(FileLoggerService fileLogger)
    {
        _fileLogger = fileLogger;
        
        // Monitor UI state every 500ms for responsive detection
        _uiMonitorTimer = new System.Timers.Timer(500);
        _uiMonitorTimer.Elapsed += OnUIMonitorTimerElapsed;
        
        _fileLogger.LogTeams("TeamsUIAutomationService initialized");
    }

    public void StartMonitoring()
    {
        if (IsMonitoring) return;
        
        IsMonitoring = true;
        _uiMonitorTimer.Start();
        _fileLogger.LogTeams("UI Automation monitoring started");
    }

    public void StopMonitoring()
    {
        if (!IsMonitoring) return;
        
        IsMonitoring = false;
        _uiMonitorTimer.Stop();
        _fileLogger.LogTeams("UI Automation monitoring stopped");
    }

    /// <summary>
    /// Reset mute/camera state tracking (e.g., when call ends)
    /// </summary>
    public void ResetCallState()
    {
        _isInCall = false;
        _isMuted = false;
        _isCameraOn = false;
        _fileLogger.LogTeams("UI Automation: Call state reset");
    }

    /// <summary>
    /// Notify that a call has started so we can begin tracking mute state
    /// </summary>
    public void NotifyCallStarted()
    {
        _isInCall = true;
        // Reset mute state at call start - Teams typically starts unmuted
        _isMuted = false;
        _isCameraOn = false;
        _fileLogger.LogTeams("UI Automation: Call started notification received");
    }

    private void OnUIMonitorTimerElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        // Only check during active calls
        if (!_isInCall)
            return;
            
        try
        {
            CheckTeamsUIState();
        }
        catch (Exception ex)
        {
            _fileLogger.LogError($"UI Automation error: {ex.Message}");
        }
    }

    private void CheckTeamsUIState()
    {
        try
        {
            // Find Teams process windows
            var teamsWindows = FindTeamsWindows();
            
            foreach (var hwnd in teamsWindows)
            {
                // Try using UI Automation API
                var muteState = FindMuteStateUsingAutomation(hwnd);
                var cameraState = FindCameraStateUsingAutomation(hwnd);
                
                if (muteState.HasValue && muteState.Value != _isMuted)
                {
                    var oldState = _isMuted;
                    _isMuted = muteState.Value;
                    
                    var eventType = _isMuted ? TeamsEventType.MicrophoneOff : TeamsEventType.MicrophoneOn;
                    _fileLogger.LogEventDetected(eventType.ToString(), 
                        oldState ? "Muted" : "Unmuted", 
                        _isMuted ? "Muted" : "Unmuted", 
                        "UIAutomation");
                    _fileLogger.LogTeams($"UI Automation detected MUTE change: {(oldState ? "Muted" : "Unmuted")} -> {(_isMuted ? "Muted" : "Unmuted")}");
                    
                    UIEventDetected?.Invoke(this, new TeamsEvent 
                    { 
                        EventType = eventType,
                        AdditionalInfo = $"Mute state changed: {(oldState ? "Muted" : "Unmuted")} -> {(_isMuted ? "Muted" : "Unmuted")}"
                    });
                }
                
                if (cameraState.HasValue && cameraState.Value != _isCameraOn)
                {
                    var oldState = _isCameraOn;
                    _isCameraOn = cameraState.Value;
                    
                    var eventType = _isCameraOn ? TeamsEventType.CameraOn : TeamsEventType.CameraOff;
                    _fileLogger.LogEventDetected(eventType.ToString(), 
                        oldState ? "On" : "Off", 
                        _isCameraOn ? "On" : "Off", 
                        "UIAutomation");
                    _fileLogger.LogTeams($"UI Automation detected CAMERA change: {(oldState ? "On" : "Off")} -> {(_isCameraOn ? "On" : "Off")}");
                    
                    UIEventDetected?.Invoke(this, new TeamsEvent 
                    { 
                        EventType = eventType,
                        AdditionalInfo = $"Camera state changed: {(oldState ? "On" : "Off")} -> {(_isCameraOn ? "On" : "Off")}"
                    });
                }
                
                // Only process first matching window
                if (muteState.HasValue || cameraState.HasValue)
                    break;
            }
        }
        catch (Exception ex)
        {
            _fileLogger.LogError($"UI Automation check error: {ex.Message}");
        }
    }

    private List<IntPtr> FindTeamsWindows()
    {
        var windows = new List<IntPtr>();
        
        EnumWindows((hwnd, lParam) =>
        {
            var title = GetWindowText(hwnd);
            var className = GetClassName(hwnd);
            
            if (!string.IsNullOrEmpty(title) && IsVisible(hwnd))
            {
                var lowerTitle = title.ToLower();
                // Look for Teams windows that might be call/meeting windows
                if (lowerTitle.Contains("microsoft teams") || 
                    className.Contains("TeamsWebView") ||
                    className.Contains("Chrome_WidgetWin"))
                {
                    // Check if it's likely a call window (has call controls)
                    if (lowerTitle.Contains("call") || 
                        lowerTitle.Contains("meeting") || 
                        lowerTitle.Contains("with") ||
                        lowerTitle.Contains("|"))
                    {
                        windows.Add(hwnd);
                    }
                }
            }
            
            return true;
        }, IntPtr.Zero);
        
        return windows;
    }

    /// <summary>
    /// Uses Windows UI Automation API to find the mute button state
    /// </summary>
    private bool? FindMuteStateUsingAutomation(IntPtr hwnd)
    {
        try
        {
            var element = AutomationElement.FromHandle(hwnd);
            if (element == null) return null;
            
            // Search for buttons with mute-related names
            var condition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
            var buttons = element.FindAll(TreeScope.Descendants, condition);
            
            foreach (AutomationElement button in buttons)
            {
                var name = button.Current.Name?.ToLower() ?? "";
                var automationId = button.Current.AutomationId?.ToLower() ?? "";
                var helpText = button.Current.HelpText?.ToLower() ?? "";
                
                // Check various properties that might indicate mute state
                // Teams button says "Unmute" when currently muted
                // Teams button says "Mute" when currently unmuted
                if (name.Contains("unmute") || automationId.Contains("unmute") || helpText.Contains("unmute"))
                {
                    return true; // Currently muted (button shows unmute option)
                }
                if ((name.Contains("mute") && !name.Contains("unmute")) || 
                    (automationId.Contains("mute") && !automationId.Contains("unmute")))
                {
                    return false; // Currently unmuted (button shows mute option)
                }
                
                // Check for keyboard shortcut hint (Ctrl+Shift+M)
                if (name.Contains("ctrl+shift+m") || helpText.Contains("ctrl+shift+m"))
                {
                    // The tooltip text often includes the action: "Unmute (Ctrl+Shift+M)" or "Mute (Ctrl+Shift+M)"
                    if (name.Contains("unmute") || helpText.Contains("unmute"))
                        return true;
                    if (name.Contains("mute"))
                        return false;
                }
            }
            
            // Also search for toggle buttons
            var toggleCondition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Custom);
            var customElements = element.FindAll(TreeScope.Descendants, toggleCondition);
            
            foreach (AutomationElement custom in customElements)
            {
                var name = custom.Current.Name?.ToLower() ?? "";
                
                if (name.Contains("unmute"))
                    return true;
                if (name.Contains("mute") && !name.Contains("unmute"))
                    return false;
            }
        }
        catch (ElementNotAvailableException)
        {
            // Window closed or became unavailable
        }
        catch (Exception ex)
        {
            _fileLogger.LogError($"UI Automation mute check error: {ex.Message}");
        }
        
        return null;
    }

    /// <summary>
    /// Uses Windows UI Automation API to find the camera button state
    /// </summary>
    private bool? FindCameraStateUsingAutomation(IntPtr hwnd)
    {
        try
        {
            var element = AutomationElement.FromHandle(hwnd);
            if (element == null) return null;
            
            var condition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
            var buttons = element.FindAll(TreeScope.Descendants, condition);
            
            foreach (AutomationElement button in buttons)
            {
                var name = button.Current.Name?.ToLower() ?? "";
                var automationId = button.Current.AutomationId?.ToLower() ?? "";
                var helpText = button.Current.HelpText?.ToLower() ?? "";
                
                // Check for camera/video buttons
                // "Turn on camera" means camera is currently off
                // "Turn off camera" means camera is currently on
                if (name.Contains("turn on camera") || name.Contains("turn on video") || 
                    name.Contains("start video") || helpText.Contains("turn on camera"))
                {
                    return false; // Camera is off (button says turn on)
                }
                if (name.Contains("turn off camera") || name.Contains("turn off video") || 
                    name.Contains("stop video") || helpText.Contains("turn off camera"))
                {
                    return true; // Camera is on (button says turn off)
                }
                
                // Check for Ctrl+Shift+O shortcut (Teams camera toggle)
                if (name.Contains("ctrl+shift+o") || helpText.Contains("ctrl+shift+o"))
                {
                    if (name.Contains("turn on") || name.Contains("start"))
                        return false;
                    if (name.Contains("turn off") || name.Contains("stop"))
                        return true;
                }
            }
        }
        catch (ElementNotAvailableException)
        {
            // Window closed
        }
        catch (Exception ex)
        {
            _fileLogger.LogError($"UI Automation camera check error: {ex.Message}");
        }
        
        return null;
    }

    private static string GetWindowText(IntPtr hwnd)
    {
        var length = GetWindowTextLength(hwnd);
        if (length == 0) return string.Empty;
        
        var sb = new StringBuilder(length + 1);
        GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string GetClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static bool IsVisible(IntPtr hwnd)
    {
        return IsWindowVisible(hwnd);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        
        StopMonitoring();
        _uiMonitorTimer.Dispose();
    }

    #region Native Methods

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    #endregion
}
