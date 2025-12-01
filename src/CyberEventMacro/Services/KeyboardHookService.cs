using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace CyberEventMacro.Services;

/// <summary>
/// Low-level keyboard hook service for capturing any key combination,
/// including global hotkeys that would normally be intercepted by Windows.
/// </summary>
public class KeyboardHookService : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
    
    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private IntPtr _hookId = IntPtr.Zero;
    private LowLevelKeyboardProc? _proc;
    private bool _isCapturing;
    private bool _disposed;

    public event EventHandler<HotkeyCapture>? HotkeyCaptured;

    public bool IsCapturing => _isCapturing;

    public void StartCapture()
    {
        if (_isCapturing) return;
        
        _proc = HookCallback;
        _hookId = SetHook(_proc);
        _isCapturing = true;
    }

    public void StopCapture()
    {
        if (!_isCapturing) return;
        
        if (_hookId != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
        
        _isCapturing = false;
    }

    private IntPtr SetHook(LowLevelKeyboardProc proc)
    {
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule!;
        return SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(curModule.ModuleName), 0);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _isCapturing && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
        {
            int vkCode = Marshal.ReadInt32(lParam);
            var key = KeyInterop.KeyFromVirtualKey(vkCode);

            // Skip if only modifier keys
            if (!IsModifierKey(key))
            {
                // Get current modifier state
                bool ctrl = IsKeyDown(0x11);  // VK_CONTROL
                bool alt = IsKeyDown(0x12);   // VK_MENU (Alt)
                bool shift = IsKeyDown(0x10); // VK_SHIFT
                bool win = IsKeyDown(0x5B) || IsKeyDown(0x5C); // VK_LWIN or VK_RWIN

                var capture = new HotkeyCapture(key, ctrl, alt, shift, win);
                
                // Invoke on UI thread
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    HotkeyCaptured?.Invoke(this, capture);
                });

                // Block the key if modifiers are pressed (to prevent global hotkey execution)
                if (ctrl || alt || win)
                {
                    return (IntPtr)1; // Block the key
                }
            }
        }

        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private static bool IsKeyDown(int vkCode)
    {
        return (GetAsyncKeyState(vkCode) & 0x8000) != 0;
    }

    private static bool IsModifierKey(Key key)
    {
        return key == Key.LeftCtrl || key == Key.RightCtrl ||
               key == Key.LeftAlt || key == Key.RightAlt ||
               key == Key.LeftShift || key == Key.RightShift ||
               key == Key.LWin || key == Key.RWin;
    }

    public void Dispose()
    {
        if (_disposed) return;
        
        StopCapture();
        _disposed = true;
        GC.SuppressFinalize(this);
    }

    ~KeyboardHookService()
    {
        Dispose();
    }
}

/// <summary>
/// Represents a captured hotkey combination.
/// </summary>
public class HotkeyCapture : EventArgs
{
    public Key Key { get; }
    public bool Ctrl { get; }
    public bool Alt { get; }
    public bool Shift { get; }
    public bool Win { get; }

    public HotkeyCapture(Key key, bool ctrl, bool alt, bool shift, bool win)
    {
        Key = key;
        Ctrl = ctrl;
        Alt = alt;
        Shift = shift;
        Win = win;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        if (Win) parts.Add("Win");
        parts.Add(ConvertKeyToString(Key));
        return string.Join(" + ", parts);
    }

    private static string ConvertKeyToString(Key key)
    {
        return key switch
        {
            // Letters
            >= Key.A and <= Key.Z => key.ToString(),
            
            // Numbers (top row)
            Key.D0 => "0",
            Key.D1 => "1",
            Key.D2 => "2",
            Key.D3 => "3",
            Key.D4 => "4",
            Key.D5 => "5",
            Key.D6 => "6",
            Key.D7 => "7",
            Key.D8 => "8",
            Key.D9 => "9",
            
            // Numpad
            Key.NumPad0 => "Numpad0",
            Key.NumPad1 => "Numpad1",
            Key.NumPad2 => "Numpad2",
            Key.NumPad3 => "Numpad3",
            Key.NumPad4 => "Numpad4",
            Key.NumPad5 => "Numpad5",
            Key.NumPad6 => "Numpad6",
            Key.NumPad7 => "Numpad7",
            Key.NumPad8 => "Numpad8",
            Key.NumPad9 => "Numpad9",
            Key.Multiply => "Multiply",
            Key.Add => "Add",
            Key.Subtract => "Subtract",
            Key.Decimal => "Decimal",
            Key.Divide => "Divide",
            
            // Function keys
            >= Key.F1 and <= Key.F24 => key.ToString(),
            
            // Navigation
            Key.Left => "Left",
            Key.Right => "Right",
            Key.Up => "Up",
            Key.Down => "Down",
            Key.Home => "Home",
            Key.End => "End",
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            Key.Insert => "Insert",
            Key.Delete => "Delete",
            
            // Common keys
            Key.Enter => "Enter",
            Key.Escape => "Escape",
            Key.Space => "Space",
            Key.Tab => "Tab",
            Key.Back => "Backspace",
            Key.CapsLock => "CapsLock",
            Key.PrintScreen => "PrintScreen",
            Key.Scroll => "ScrollLock",
            Key.Pause => "Pause",
            Key.NumLock => "NumLock",
            
            // Punctuation
            Key.OemTilde => "Tilde",
            Key.OemMinus => "Minus",
            Key.OemPlus => "Plus",
            Key.OemOpenBrackets => "OpenBracket",
            Key.OemCloseBrackets => "CloseBracket",
            Key.OemPipe => "Backslash",
            Key.OemSemicolon => "Semicolon",
            Key.OemQuotes => "Quote",
            Key.OemComma => "Comma",
            Key.OemPeriod => "Period",
            Key.OemQuestion => "Slash",
            
            // Media keys
            Key.MediaPlayPause => "MediaPlayPause",
            Key.MediaStop => "MediaStop",
            Key.MediaPreviousTrack => "MediaPrev",
            Key.MediaNextTrack => "MediaNext",
            Key.VolumeMute => "VolumeMute",
            Key.VolumeDown => "VolumeDown",
            Key.VolumeUp => "VolumeUp",
            
            _ => key.ToString()
        };
    }
}
