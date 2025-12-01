using System.Windows;
using CyberEventMacro.Services;

namespace CyberEventMacro;

public partial class App : Application
{
    // Note: Services are now managed by MainViewModel

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        
        // Log startup
        System.Diagnostics.Debug.WriteLine("CyberEventMacro starting...");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        System.Diagnostics.Debug.WriteLine("CyberEventMacro exiting...");
        base.OnExit(e);
    }
}
