using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using CyberEventMacro.Models;
using CyberEventMacro.ViewModels;
using CyberEventMacro.Services;

namespace CyberEventMacro.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly ThemeService _themeService;
    private bool _isExiting = false;

    public static readonly RoutedCommand ShowWindowCommand = new();

    public MainWindow()
    {
        InitializeComponent();
        
        _viewModel = new MainViewModel();
        DataContext = _viewModel;
        
        // Initialize theme service and set tray icon
        _themeService = new ThemeService();
        UpdateTrayIcon();
        _themeService.ThemeChanged += OnThemeChanged;
        
        // Bind collections
        RulesListBox.ItemsSource = _viewModel.Rules;
        EventLogListBox.ItemsSource = _viewModel.EventLog;
        
        // Subscribe to property changes
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        
        // Load settings into UI
        LoadSettingsToUI();
        
        // Update status
        UpdateStatus();
        UpdateRuleCount();

        // Command bindings
        CommandBindings.Add(new CommandBinding(ShowWindowCommand, (s, e) => ShowAndActivate()));
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.IsMonitoring):
                UpdateMonitoringUI();
                break;
            case nameof(MainViewModel.IsTeamsRunning):
                UpdateTeamsStatus();
                break;
            case nameof(MainViewModel.CurrentPresence):
                PresenceText.Text = _viewModel.CurrentPresence;
                break;
            case nameof(MainViewModel.StatusMessage):
                StatusBarText.Text = _viewModel.StatusMessage;
                break;
        }
    }

    private void UpdateMonitoringUI()
    {
        MonitoringButton.Content = _viewModel.MonitoringButtonText;
        TrayStartMenuItem.Visibility = _viewModel.IsMonitoring ? Visibility.Collapsed : Visibility.Visible;
        TrayStopMenuItem.Visibility = _viewModel.IsMonitoring ? Visibility.Visible : Visibility.Collapsed;
        
        if (_viewModel.IsMonitoring)
        {
            TrayIcon.ToolTipText = "CyberEvent Macro - Monitoring";
        }
        else
        {
            TrayIcon.ToolTipText = "CyberEvent Macro - Stopped";
        }
    }

    private void UpdateTeamsStatus()
    {
        if (_viewModel.IsTeamsRunning)
        {
            TeamsStatusIndicator.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50"));
            TeamsStatusText.Text = "Teams Running";
        }
        else
        {
            TeamsStatusIndicator.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#808080"));
            TeamsStatusText.Text = "Teams Not Running";
        }
    }

    private void UpdateStatus()
    {
        UpdateTeamsStatus();
        UpdateMonitoringUI();
    }

    private void UpdateRuleCount()
    {
        RuleCountText.Text = $"{_viewModel.Rules.Count} rule(s)";
    }

    private void LoadSettingsToUI()
    {
        var settings = _viewModel.Settings;
        StartMinimizedCheckBox.IsChecked = settings.StartMinimized;
        MinimizeToTrayCheckBox.IsChecked = settings.MinimizeToTray;
        StartWithWindowsCheckBox.IsChecked = settings.StartWithWindows;
        ShowNotificationsCheckBox.IsChecked = settings.ShowNotifications;
        PollingIntervalTextBox.Text = settings.PollingIntervalMs.ToString();
        TeamsLogPathTextBox.Text = settings.TeamsLogPath ?? string.Empty;
        LogEventsCheckBox.IsChecked = settings.LogEvents;
        MaxLogEntriesTextBox.Text = settings.MaxLogEntries.ToString();
        FileLoggingCheckBox.IsChecked = _viewModel.IsFileLoggingEnabled;
        LogFilePathTextBox.Text = _viewModel.LogFilePath;
    }

    private void MonitoringButton_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ToggleMonitoring();
    }

    private void AddRule_Click(object sender, RoutedEventArgs e)
    {
        var editor = new RuleEditorWindow();
        if (editor.ShowDialog() == true && editor.Rule != null)
        {
            _viewModel.AddRule(editor.Rule);
            UpdateRuleCount();
        }
    }

    private void EditRule_Click(object sender, RoutedEventArgs e)
    {
        if (RulesListBox.SelectedItem is EventRule rule)
        {
            var editor = new RuleEditorWindow(rule);
            if (editor.ShowDialog() == true && editor.Rule != null)
            {
                _viewModel.UpdateRule(editor.Rule);
            }
        }
    }

    private void DeleteRule_Click(object sender, RoutedEventArgs e)
    {
        if (RulesListBox.SelectedItem is EventRule rule)
        {
            var result = MessageBox.Show(
                $"Are you sure you want to delete the rule '{rule.Name}'?",
                "Confirm Delete",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                _viewModel.RemoveRule(rule);
                UpdateRuleCount();
            }
        }
    }

    private void RulesListBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        var hasSelection = RulesListBox.SelectedItem != null;
        EditRuleButton.IsEnabled = hasSelection;
        TestRuleButton.IsEnabled = hasSelection;
        DeleteRuleButton.IsEnabled = hasSelection;
    }

    private void RulesListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Only trigger edit if we clicked on an item (not empty space)
        if (RulesListBox.SelectedItem is EventRule rule)
        {
            var editor = new RuleEditorWindow(rule);
            if (editor.ShowDialog() == true && editor.Rule != null)
            {
                _viewModel.UpdateRule(editor.Rule);
            }
        }
    }

    private async void TestRule_Click(object sender, RoutedEventArgs e)
    {
        if (RulesListBox.SelectedItem is EventRule rule)
        {
            TestRuleButton.IsEnabled = false;
            TestRuleButton.Content = "⏳ Testing...";
            
            try
            {
                var result = await _viewModel.TestRuleAsync(rule);
                
                if (result.Success)
                {
                    MessageBox.Show(
                        $"Rule executed successfully!\n\n{result.Message}",
                        "Test Successful",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(
                        $"Rule execution failed:\n\n{result.Message}",
                        "Test Failed",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Error testing rule:\n\n{ex.Message}",
                    "Test Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                TestRuleButton.Content = "▶️ Test";
                TestRuleButton.IsEnabled = true;
            }
        }
    }

    private void RuleEnabled_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.CheckBox checkBox && 
            checkBox.DataContext is EventRule rule)
        {
            _viewModel.UpdateRule(rule);
        }
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ClearLog();
    }

    private void ExportRules_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Rules.Count == 0)
        {
            MessageBox.Show("No rules to export.", "Export Rules", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
            DefaultExt = ".json",
            FileName = $"CyberEventMacro_Rules_{DateTime.Now:yyyyMMdd}",
            Title = "Export Rules"
        };

        if (dialog.ShowDialog() == true)
        {
            try
            {
                var json = _viewModel.ExportRules();
                System.IO.File.WriteAllText(dialog.FileName, json);
                MessageBox.Show($"Successfully exported {_viewModel.Rules.Count} rule(s) to:\n{dialog.FileName}", 
                    "Export Successful", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to export rules:\n{ex.Message}", 
                    "Export Failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void ImportRules_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
            Title = "Import Rules"
        };

        if (dialog.ShowDialog() == true)
        {
            try
            {
                var json = System.IO.File.ReadAllText(dialog.FileName);
                
                // Ask user whether to replace or merge
                var result = MessageBox.Show(
                    "How would you like to import the rules?\n\n" +
                    "Yes - Replace all existing rules\n" +
                    "No - Merge with existing rules\n" +
                    "Cancel - Cancel import",
                    "Import Rules",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.Cancel)
                    return;

                bool replaceExisting = result == MessageBoxResult.Yes;
                
                var (imported, skipped, message) = _viewModel.ImportRules(json, replaceExisting);
                
                UpdateRuleCount();
                
                MessageBox.Show(message, "Import Complete", MessageBoxButton.OK, 
                    imported > 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to import rules:\n{ex.Message}", 
                    "Import Failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        var settings = _viewModel.Settings;
        settings.StartMinimized = StartMinimizedCheckBox.IsChecked ?? false;
        settings.MinimizeToTray = MinimizeToTrayCheckBox.IsChecked ?? true;
        settings.StartWithWindows = StartWithWindowsCheckBox.IsChecked ?? false;
        settings.ShowNotifications = ShowNotificationsCheckBox.IsChecked ?? true;
        
        if (int.TryParse(PollingIntervalTextBox.Text, out int interval))
            settings.PollingIntervalMs = interval;
        
        settings.TeamsLogPath = string.IsNullOrWhiteSpace(TeamsLogPathTextBox.Text) ? null : TeamsLogPathTextBox.Text;
        settings.LogEvents = LogEventsCheckBox.IsChecked ?? true;
        
        if (int.TryParse(MaxLogEntriesTextBox.Text, out int maxEntries))
            settings.MaxLogEntries = maxEntries;

        _viewModel.SaveSettings();

        // Handle Start with Windows
        SetStartWithWindows(settings.StartWithWindows);
    }

    private void BrowseTeamsLog_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Log files (*.txt;*.log)|*.txt;*.log|All files (*.*)|*.*",
            Title = "Select Teams Log File"
        };

        if (dialog.ShowDialog() == true)
        {
            TeamsLogPathTextBox.Text = dialog.FileName;
        }
    }

    private void FileLogging_Changed(object sender, RoutedEventArgs e)
    {
        // Check if viewmodel is initialized (event can fire during XAML loading)
        if (_viewModel != null && FileLoggingCheckBox != null)
        {
            _viewModel.IsFileLoggingEnabled = FileLoggingCheckBox.IsChecked ?? true;
        }
    }

    private void OpenLogFolder_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.OpenLogFolder();
    }

    private void OpenLogFile_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.OpenCurrentLogFile();
    }

    private static void SetStartWithWindows(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (key != null)
            {
                if (enable)
                {
                    var exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        key.SetValue("CyberEventMacro", $"\"{exePath}\"");
                    }
                }
                else
                {
                    key.DeleteValue("CyberEventMacro", false);
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not update startup settings: {ex.Message}", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    #region Quick Add Templates

    private void QuickAddMuteOnMeeting_Click(object sender, RoutedEventArgs e)
    {
        var rule = new EventRule
        {
            Name = "Mute System on Meeting",
            Description = "Mutes system volume when a meeting starts",
            Trigger = new Models.EventTrigger
            {
                EventType = TeamsEventType.MeetingStarted
            },
            Action = new EventAction
            {
                ActionType = ActionType.RunCommand,
                Command = "nircmd.exe mutesysvolume 1",
                HideCommandWindow = true
            }
        };
        
        _viewModel.AddRule(rule);
        UpdateRuleCount();
    }

    private void QuickAddUnmuteOnMeetingEnd_Click(object sender, RoutedEventArgs e)
    {
        var rule = new EventRule
        {
            Name = "Unmute System on Meeting End",
            Description = "Unmutes system volume when a meeting ends",
            Trigger = new Models.EventTrigger
            {
                EventType = TeamsEventType.MeetingEnded
            },
            Action = new EventAction
            {
                ActionType = ActionType.RunCommand,
                Command = "nircmd.exe mutesysvolume 0",
                HideCommandWindow = true
            }
        };
        
        _viewModel.AddRule(rule);
        UpdateRuleCount();
    }

    private void QuickAddDndLighting_Click(object sender, RoutedEventArgs e)
    {
        var rule = new EventRule
        {
            Name = "DND Mode Active",
            Description = "Trigger action when entering Do Not Disturb mode",
            Trigger = new Models.EventTrigger
            {
                EventType = TeamsEventType.PresenceChanged,
                ToStatus = TeamsPresenceStatus.DoNotDisturb
            },
            Action = new EventAction
            {
                ActionType = ActionType.SimulateHotkey,
                Hotkey = new HotkeyDefinition { Ctrl = true, Alt = true, Key = "D" }
            }
        };
        
        _viewModel.AddRule(rule);
        UpdateRuleCount();
    }

    private void QuickAddSoundOnMention_Click(object sender, RoutedEventArgs e)
    {
        var rule = new EventRule
        {
            Name = "Sound on Mention",
            Description = "Play a sound when mentioned in Teams",
            Trigger = new Models.EventTrigger
            {
                EventType = TeamsEventType.NewMention
            },
            Action = new EventAction
            {
                ActionType = ActionType.PlaySound,
                SoundFilePath = @"C:\Windows\Media\notify.wav"
            }
        };
        
        _viewModel.AddRule(rule);
        UpdateRuleCount();
    }

    private void QuickAddLaunchOnAvailable_Click(object sender, RoutedEventArgs e)
    {
        var rule = new EventRule
        {
            Name = "Launch App on Available",
            Description = "Launch an application when status becomes Available",
            IsEnabled = false, // Disabled by default - user needs to configure
            Trigger = new Models.EventTrigger
            {
                EventType = TeamsEventType.PresenceChanged,
                ToStatus = TeamsPresenceStatus.Available
            },
            Action = new EventAction
            {
                ActionType = ActionType.ExecuteFile,
                FilePath = @"C:\path\to\your\app.exe"
            }
        };
        
        _viewModel.AddRule(rule);
        UpdateRuleCount();
        
        MessageBox.Show("Template added. Please edit the rule to configure the application path.", 
            "Configure Required", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    #endregion

    #region Common Actions Library (Copy to Clipboard)

    private void CopyActionToClipboard(string actionType, string command, string description)
    {
        try
        {
            Clipboard.SetText(command);
            _viewModel.AddLogEntry($"Copied to clipboard: {description}");
            StatusBarText.Text = $"✓ Copied: {description}";
        }
        catch (Exception ex)
        {
            _viewModel.AddLogEntry($"Copy failed: {ex.Message}");
        }
    }

    // Audio Control Actions
    private void CopyAction_MuteVolume_Click(object sender, RoutedEventArgs e)
    {
        CopyActionToClipboard("Shell", "nircmd mutesysvolume 1", "Mute System Volume");
    }

    private void CopyAction_UnmuteVolume_Click(object sender, RoutedEventArgs e)
    {
        CopyActionToClipboard("Shell", "nircmd mutesysvolume 0", "Unmute System Volume");
    }

    private void CopyAction_SetVolume50_Click(object sender, RoutedEventArgs e)
    {
        CopyActionToClipboard("Shell", "nircmd setsysvolume 32767", "Set Volume to 50%");
    }

    // Display Control Actions
    private void CopyAction_MonitorOff_Click(object sender, RoutedEventArgs e)
    {
        CopyActionToClipboard("Shell", "nircmd monitor off", "Turn Off Monitor");
    }

    private void CopyAction_LockWorkstation_Click(object sender, RoutedEventArgs e)
    {
        CopyActionToClipboard("Shell", "rundll32 user32.dll,LockWorkStation", "Lock Workstation");
    }

    private void CopyAction_Screensaver_Click(object sender, RoutedEventArgs e)
    {
        CopyActionToClipboard("Shell", "nircmd screensaver", "Start Screensaver");
    }

    // Smart Home / IoT Actions
    private void CopyAction_HttpGet_Click(object sender, RoutedEventArgs e)
    {
        CopyActionToClipboard("Shell", "curl \"http://YOUR_DEVICE_IP/api/endpoint\"", "HTTP GET Request (edit URL)");
    }

    private void CopyAction_HttpPost_Click(object sender, RoutedEventArgs e)
    {
        CopyActionToClipboard("Shell", "curl -X POST -H \"Content-Type: application/json\" -d \"{\\\"state\\\":\\\"on\\\"}\" \"http://YOUR_DEVICE_IP/api/endpoint\"", "HTTP POST Request (edit URL/data)");
    }

    // System Actions
    private void CopyAction_Notification_Click(object sender, RoutedEventArgs e)
    {
        string psCommand = "powershell -Command \"[Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null; $xml = [Windows.UI.Notifications.ToastNotificationManager]::GetTemplateContent([Windows.UI.Notifications.ToastTemplateType]::ToastText01); $xml.GetElementsByTagName('text')[0].AppendChild($xml.CreateTextNode('Your notification message')) | Out-Null; [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('CyberEventMacro').Show([Windows.UI.Notifications.ToastNotification]::new($xml))\"";
        CopyActionToClipboard("Shell", psCommand, "Desktop Notification (edit message)");
    }

    private void CopyAction_PowerShell_Click(object sender, RoutedEventArgs e)
    {
        CopyActionToClipboard("Shell", "powershell -ExecutionPolicy Bypass -File \"C:\\path\\to\\your\\script.ps1\"", "PowerShell Script (edit path)");
    }

    private void CopyAction_FocusAssist_Click(object sender, RoutedEventArgs e)
    {
        // Focus Assist can be toggled via Settings URI or registry
        string command = "powershell -Command \"Start-Process 'ms-settings:quiethours'\"";
        CopyActionToClipboard("Shell", command, "Open Focus Assist Settings");
    }

    #endregion

    #region Window Management

    private void Window_StateChanged(object sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized && (_viewModel.Settings.MinimizeToTray))
        {
            Hide();
            ShowInTaskbar = false;
        }
    }

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_isExiting && _viewModel.Settings.MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
            ShowInTaskbar = false;
        }
        else
        {
            _viewModel.Cleanup();
            _themeService.Dispose();
            TrayIcon.Dispose();
        }
    }

    private void ShowAndActivate()
    {
        Show();
        ShowInTaskbar = true;
        WindowState = WindowState.Normal;
        Activate();
    }

    #endregion

    #region System Tray

    private void UpdateTrayIcon()
    {
        // Create icon that contrasts with system theme
        var icon = _themeService.CreateTrayIcon();
        TrayIcon.Icon = icon;
    }

    private void OnThemeChanged(object? sender, bool isLightTheme)
    {
        // Update tray icon when system theme changes
        Dispatcher.Invoke(() => UpdateTrayIcon());
    }

    private void TrayShow_Click(object sender, RoutedEventArgs e)
    {
        ShowAndActivate();
    }

    private void TrayStartMonitoring_Click(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.IsMonitoring)
        {
            _viewModel.ToggleMonitoring();
        }
    }

    private void TrayStopMonitoring_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.IsMonitoring)
        {
            _viewModel.ToggleMonitoring();
        }
    }

    private void TrayExit_Click(object sender, RoutedEventArgs e)
    {
        _isExiting = true;
        Application.Current.Shutdown();
    }

    #endregion
}
