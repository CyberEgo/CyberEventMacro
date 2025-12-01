using System.Diagnostics;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using WindowsInput;
using WindowsInput.Native;
using CyberEventMacro.Models;

namespace CyberEventMacro.Services;

/// <summary>
/// Service for executing actions (running files, simulating hotkeys, etc.)
/// </summary>
public class ActionExecutorService
{
    private readonly InputSimulator _inputSimulator;

    public event EventHandler<ActionExecutionResult>? ActionExecuted;

    public ActionExecutorService()
    {
        _inputSimulator = new InputSimulator();
    }

    public async Task<ActionExecutionResult> ExecuteAsync(EventAction action)
    {
        try
        {
            return action.ActionType switch
            {
                ActionType.ExecuteFile => await ExecuteFileAsync(action),
                ActionType.SimulateHotkey => await SimulateHotkeyAsync(action),
                ActionType.RunCommand => await RunCommandAsync(action),
                ActionType.PlaySound => await PlaySoundAsync(action),
                _ => new ActionExecutionResult { Success = false, Message = "Unknown action type" }
            };
        }
        catch (Exception ex)
        {
            var result = new ActionExecutionResult
            {
                Success = false,
                Message = ex.Message,
                Exception = ex
            };
            ActionExecuted?.Invoke(this, result);
            return result;
        }
    }

    private async Task<ActionExecutionResult> ExecuteFileAsync(EventAction action)
    {
        if (string.IsNullOrEmpty(action.FilePath) || !File.Exists(action.FilePath))
        {
            return new ActionExecutionResult
            {
                Success = false,
                Message = $"File not found: {action.FilePath}"
            };
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = action.FilePath,
            Arguments = action.Arguments ?? string.Empty,
            UseShellExecute = true
        };

        if (action.RunAsAdmin)
        {
            startInfo.Verb = "runas";
        }

        var process = Process.Start(startInfo);
        
        if (action.WaitForExit && process != null)
        {
            await process.WaitForExitAsync();
        }

        var result = new ActionExecutionResult
        {
            Success = true,
            Message = $"Executed: {Path.GetFileName(action.FilePath)}"
        };
        
        ActionExecuted?.Invoke(this, result);
        return result;
    }

    private async Task<ActionExecutionResult> SimulateHotkeyAsync(EventAction action)
    {
        if (action.Hotkey == null || string.IsNullOrEmpty(action.Hotkey.Key))
        {
            return new ActionExecutionResult
            {
                Success = false,
                Message = "No hotkey defined"
            };
        }

        await Task.Delay(action.HotkeyDelayMs);

        var modifiers = new List<VirtualKeyCode>();
        
        if (action.Hotkey.Ctrl)
            modifiers.Add(VirtualKeyCode.CONTROL);
        if (action.Hotkey.Alt)
            modifiers.Add(VirtualKeyCode.MENU);
        if (action.Hotkey.Shift)
            modifiers.Add(VirtualKeyCode.SHIFT);
        if (action.Hotkey.Win)
            modifiers.Add(VirtualKeyCode.LWIN);

        var key = ParseVirtualKeyCode(action.Hotkey.Key);

        if (modifiers.Count > 0)
        {
            _inputSimulator.Keyboard.ModifiedKeyStroke(modifiers, key);
        }
        else
        {
            _inputSimulator.Keyboard.KeyPress(key);
        }

        var result = new ActionExecutionResult
        {
            Success = true,
            Message = $"Hotkey pressed: {action.Hotkey}"
        };
        
        ActionExecuted?.Invoke(this, result);
        return result;
    }

    private async Task<ActionExecutionResult> RunCommandAsync(EventAction action)
    {
        if (string.IsNullOrEmpty(action.Command))
        {
            return new ActionExecutionResult
            {
                Success = false,
                Message = "No command specified"
            };
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c {action.Command}",
            UseShellExecute = false,
            CreateNoWindow = action.HideCommandWindow,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        var process = Process.Start(startInfo);
        if (process != null)
        {
            await process.WaitForExitAsync();
        }

        var result = new ActionExecutionResult
        {
            Success = true,
            Message = $"Command executed: {action.Command.Substring(0, Math.Min(50, action.Command.Length))}"
        };
        
        ActionExecuted?.Invoke(this, result);
        return result;
    }

    private async Task<ActionExecutionResult> PlaySoundAsync(EventAction action)
    {
        if (string.IsNullOrEmpty(action.SoundFilePath) || !File.Exists(action.SoundFilePath))
        {
            return new ActionExecutionResult
            {
                Success = false,
                Message = $"Sound file not found: {action.SoundFilePath}"
            };
        }

        await Task.Run(() =>
        {
            using var player = new SoundPlayer(action.SoundFilePath);
            player.PlaySync();
        });

        var result = new ActionExecutionResult
        {
            Success = true,
            Message = $"Sound played: {Path.GetFileName(action.SoundFilePath)}"
        };
        
        ActionExecuted?.Invoke(this, result);
        return result;
    }

    private static VirtualKeyCode ParseVirtualKeyCode(string key)
    {
        key = key.ToUpper().Trim();

        // Handle function keys
        if (key.StartsWith("F") && int.TryParse(key.Substring(1), out int fNum) && fNum >= 1 && fNum <= 24)
        {
            return (VirtualKeyCode)((int)VirtualKeyCode.F1 + fNum - 1);
        }

        // Handle special keys
        return key switch
        {
            "ENTER" or "RETURN" => VirtualKeyCode.RETURN,
            "ESC" or "ESCAPE" => VirtualKeyCode.ESCAPE,
            "SPACE" => VirtualKeyCode.SPACE,
            "TAB" => VirtualKeyCode.TAB,
            "BACKSPACE" or "BACK" => VirtualKeyCode.BACK,
            "DELETE" or "DEL" => VirtualKeyCode.DELETE,
            "INSERT" or "INS" => VirtualKeyCode.INSERT,
            "HOME" => VirtualKeyCode.HOME,
            "END" => VirtualKeyCode.END,
            "PAGEUP" or "PGUP" => VirtualKeyCode.PRIOR,
            "PAGEDOWN" or "PGDN" => VirtualKeyCode.NEXT,
            "UP" => VirtualKeyCode.UP,
            "DOWN" => VirtualKeyCode.DOWN,
            "LEFT" => VirtualKeyCode.LEFT,
            "RIGHT" => VirtualKeyCode.RIGHT,
            "PRINTSCREEN" or "PRTSC" => VirtualKeyCode.SNAPSHOT,
            "SCROLLLOCK" => VirtualKeyCode.SCROLL,
            "PAUSE" => VirtualKeyCode.PAUSE,
            "NUMLOCK" => VirtualKeyCode.NUMLOCK,
            "CAPSLOCK" => VirtualKeyCode.CAPITAL,
            "VOLUMEUP" => VirtualKeyCode.VOLUME_UP,
            "VOLUMEDOWN" => VirtualKeyCode.VOLUME_DOWN,
            "VOLUMEMUTE" or "MUTE" => VirtualKeyCode.VOLUME_MUTE,
            "MEDIANEXT" => VirtualKeyCode.MEDIA_NEXT_TRACK,
            "MEDIAPREV" => VirtualKeyCode.MEDIA_PREV_TRACK,
            "MEDIAPLAY" => VirtualKeyCode.MEDIA_PLAY_PAUSE,
            "MEDIASTOP" => VirtualKeyCode.MEDIA_STOP,
            _ when key.Length == 1 => (VirtualKeyCode)char.ToUpper(key[0]),
            _ => VirtualKeyCode.VK_A // Default fallback
        };
    }
}

public class ActionExecutionResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public Exception? Exception { get; set; }
}
