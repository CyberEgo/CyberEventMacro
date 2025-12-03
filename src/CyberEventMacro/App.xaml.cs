using System;
using System.Threading;
using System.Windows;
using CyberEventMacro.Services;

namespace CyberEventMacro;

public partial class App : Application
{
    private static Mutex? _mutex;
    private const string MutexName = "CyberEventMacro_SingleInstance_Mutex";

    protected override void OnStartup(StartupEventArgs e)
    {
        // Check for existing instance
        bool createdNew;
        _mutex = new Mutex(true, MutexName, out createdNew);

        if (!createdNew)
        {
            // Another instance is already running
            MessageBox.Show(
                "CyberEvent Macro is already running.\n\nCheck the system tray for the existing instance.",
                "Already Running",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            
            // Try to bring existing window to front
            BringExistingInstanceToFront();
            
            Shutdown();
            return;
        }

        base.OnStartup(e);
        
        // Log startup
        System.Diagnostics.Debug.WriteLine("CyberEventMacro starting...");
    }

    private void BringExistingInstanceToFront()
    {
        try
        {
            // Find and activate the existing window
            var processes = System.Diagnostics.Process.GetProcessesByName("CyberEventMacro");
            foreach (var process in processes)
            {
                if (process.Id != Environment.ProcessId && process.MainWindowHandle != IntPtr.Zero)
                {
                    SetForegroundWindow(process.MainWindowHandle);
                    ShowWindow(process.MainWindowHandle, SW_RESTORE);
                    break;
                }
            }
        }
        catch
        {
            // Silently fail - user can manually find the tray icon
        }
    }

    private const int SW_RESTORE = 9;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    protected override void OnExit(ExitEventArgs e)
    {
        System.Diagnostics.Debug.WriteLine("CyberEventMacro exiting...");
        
        // Release the mutex
        _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        
        base.OnExit(e);
    }
}
