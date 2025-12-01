using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Drawing;
using System.IO;
using Microsoft.Win32;

namespace CyberEventMacro.Services;

/// <summary>
/// Service for detecting Windows system theme and providing appropriate icons.
/// </summary>
public class ThemeService : IDisposable
{
    private const string RegistryKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string RegistryValueName = "SystemUsesLightTheme";
    
    private bool _disposed = false;
    
    public event EventHandler<bool>? ThemeChanged;
    
    /// <summary>
    /// Returns true if the system is using light theme, false for dark theme.
    /// </summary>
    public bool IsLightTheme => GetSystemTheme();
    
    /// <summary>
    /// Returns true if the system is using dark theme.
    /// </summary>
    public bool IsDarkTheme => !IsLightTheme;

    public ThemeService()
    {
        // Subscribe to system theme changes via registry
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General)
        {
            // Theme might have changed
            ThemeChanged?.Invoke(this, IsLightTheme);
        }
    }

    /// <summary>
    /// Gets the current Windows system theme.
    /// </summary>
    /// <returns>True for light theme, false for dark theme.</returns>
    private static bool GetSystemTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryKeyPath);
            if (key != null)
            {
                var value = key.GetValue(RegistryValueName);
                if (value is int intValue)
                {
                    return intValue == 1; // 1 = light theme, 0 = dark theme
                }
            }
        }
        catch
        {
            // If we can't read the registry, assume dark theme (more common for this type of app)
        }
        
        return false; // Default to dark theme
    }

    /// <summary>
    /// Creates a tray icon that contrasts with the system theme.
    /// For light theme: returns a dark icon
    /// For dark theme: returns a light icon
    /// </summary>
    public Icon CreateTrayIcon()
    {
        bool useDarkIcon = IsLightTheme; // Light theme needs dark icon for contrast
        return CreateIconFromGeometry(useDarkIcon);
    }

    /// <summary>
    /// Creates a simple lightning bolt icon programmatically.
    /// </summary>
    /// <param name="dark">If true, creates a dark icon. If false, creates a light icon.</param>
    private static Icon CreateIconFromGeometry(bool dark)
    {
        // Create a 32x32 bitmap for the icon
        int size = 32;
        
        using var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        
        // Enable high quality rendering
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        
        // Clear with transparent background
        graphics.Clear(System.Drawing.Color.Transparent);
        
        // Choose color based on theme - need high contrast
        var iconColor = dark 
            ? System.Drawing.Color.FromArgb(255, 30, 30, 30)      // Dark gray/black for light themes
            : System.Drawing.Color.FromArgb(255, 255, 255, 255);  // White for dark themes
        
        using var brush = new SolidBrush(iconColor);
        using var pen = new System.Drawing.Pen(iconColor, 1.5f);
        
        // Draw a lightning bolt ⚡ shape
        // Scaled to fit in 32x32 with some padding
        var points = new System.Drawing.PointF[]
        {
            new(18, 2),   // Top right of upper part
            new(8, 15),   // Left point middle
            new(14, 15),  // Right of middle notch
            new(10, 30),  // Bottom point
            new(24, 13),  // Right point middle  
            new(18, 13),  // Left of middle notch
            new(22, 2),   // Back to start area
        };
        
        graphics.FillPolygon(brush, points);
        graphics.DrawPolygon(pen, points);
        
        // Create icon from bitmap
        IntPtr hIcon = bitmap.GetHicon();
        Icon icon = Icon.FromHandle(hIcon);
        
        // Clone the icon to detach from the handle
        Icon clonedIcon = (Icon)icon.Clone();
        
        // Destroy the original handle
        DestroyIcon(hIcon);
        
        return clonedIcon;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
    private static extern bool DestroyIcon(IntPtr handle);

    /// <summary>
    /// Creates an ImageSource for WPF from the tray icon.
    /// </summary>
    public ImageSource CreateTrayIconImageSource()
    {
        using var icon = CreateTrayIcon();
        using var bitmap = icon.ToBitmap();
        using var stream = new MemoryStream();
        
        bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        stream.Position = 0;
        
        var bitmapImage = new BitmapImage();
        bitmapImage.BeginInit();
        bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
        bitmapImage.StreamSource = stream;
        bitmapImage.EndInit();
        bitmapImage.Freeze();
        
        return bitmapImage;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }
}
