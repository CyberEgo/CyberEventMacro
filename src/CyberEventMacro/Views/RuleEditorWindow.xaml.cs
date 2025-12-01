using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using CyberEventMacro.Models;
using CyberEventMacro.Services;
using CyberEventMacro.ViewModels;

namespace CyberEventMacro.Views;

public partial class RuleEditorWindow : Window
{
    private readonly RuleEditorViewModel _viewModel;
    private readonly string? _existingRuleId;
    private readonly KeyboardHookService _keyboardHook;
    
    public EventRule? Rule { get; private set; }

    public RuleEditorWindow(EventRule? existingRule = null)
    {
        InitializeComponent();
        
        _viewModel = new RuleEditorViewModel();
        _existingRuleId = existingRule?.Id;
        
        // Initialize keyboard hook for hotkey capture
        _keyboardHook = new KeyboardHookService();
        _keyboardHook.HotkeyCaptured += OnHotkeyCaptured;
        
        // Populate combo boxes
        EventTypeComboBox.ItemsSource = _viewModel.EventTypes;
        FromStatusComboBox.ItemsSource = _viewModel.PresenceStatuses;
        ToStatusComboBox.ItemsSource = _viewModel.PresenceStatuses;
        ActionTypeComboBox.ItemsSource = _viewModel.ActionTypes;

        // Set display member paths
        FromStatusComboBox.DisplayMemberPath = "";
        ToStatusComboBox.DisplayMemberPath = "";
        
        // Add "Any" display for null values
        FromStatusComboBox.ItemStringFormat = "{0}";
        ToStatusComboBox.ItemStringFormat = "{0}";

        if (existingRule != null)
        {
            Title = "Edit Rule";
            LoadRule(existingRule);
        }
        else
        {
            Title = "Add New Rule";
            EventTypeComboBox.SelectedIndex = 0;
            ActionTypeComboBox.SelectedIndex = 1; // Default to SimulateHotkey
            FromStatusComboBox.SelectedIndex = 0;
            ToStatusComboBox.SelectedIndex = 0;
        }
        
        UpdateActionPanelVisibility();
        UpdatePresencePanelVisibility();
    }

    private void LoadRule(EventRule rule)
    {
        _viewModel.LoadFromRule(rule);
        
        NameTextBox.Text = rule.Name;
        DescriptionTextBox.Text = rule.Description;
        IsEnabledCheckBox.IsChecked = rule.IsEnabled;
        CooldownTextBox.Text = rule.CooldownSeconds.ToString();
        IgnoreCooldownCheckBox.IsChecked = rule.IgnoreCooldown;
        
        EventTypeComboBox.SelectedItem = rule.Trigger.EventType;
        FromStatusComboBox.SelectedItem = rule.Trigger.FromStatus;
        ToStatusComboBox.SelectedItem = rule.Trigger.ToStatus;
        
        ActionTypeComboBox.SelectedItem = rule.Action.ActionType;
        FilePathTextBox.Text = rule.Action.FilePath ?? string.Empty;
        ArgumentsTextBox.Text = rule.Action.Arguments ?? string.Empty;
        RunAsAdminCheckBox.IsChecked = rule.Action.RunAsAdmin;
        WaitForExitCheckBox.IsChecked = rule.Action.WaitForExit;
        HotkeyTextBox.Text = rule.Action.Hotkey?.ToString() ?? string.Empty;
        HotkeyDelayTextBox.Text = rule.Action.HotkeyDelayMs.ToString();
        CommandTextBox.Text = rule.Action.Command ?? string.Empty;
        HideCommandWindowCheckBox.IsChecked = rule.Action.HideCommandWindow;
        SoundFilePathTextBox.Text = rule.Action.SoundFilePath ?? string.Empty;
    }

    private void EventTypeComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        UpdatePresencePanelVisibility();
    }

    private void ActionTypeComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        UpdateActionPanelVisibility();
    }

    private void UpdatePresencePanelVisibility()
    {
        if (PresencePanel == null) return;
        
        var eventType = (TeamsEventType?)EventTypeComboBox.SelectedItem ?? TeamsEventType.PresenceChanged;
        PresencePanel.Visibility = eventType == TeamsEventType.PresenceChanged 
            ? Visibility.Visible 
            : Visibility.Collapsed;
    }

    private void UpdateActionPanelVisibility()
    {
        if (ExecuteFilePanel == null || HotkeyPanel == null || CommandPanel == null || SoundPanel == null)
            return;

        var actionType = (ActionType?)ActionTypeComboBox.SelectedItem ?? ActionType.SimulateHotkey;
        
        ExecuteFilePanel.Visibility = actionType == ActionType.ExecuteFile ? Visibility.Visible : Visibility.Collapsed;
        HotkeyPanel.Visibility = actionType == ActionType.SimulateHotkey ? Visibility.Visible : Visibility.Collapsed;
        CommandPanel.Visibility = actionType == ActionType.RunCommand ? Visibility.Visible : Visibility.Collapsed;
        SoundPanel.Visibility = actionType == ActionType.PlaySound ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BrowseFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Executable files (*.exe)|*.exe|All files (*.*)|*.*",
            Title = "Select Executable"
        };

        if (dialog.ShowDialog() == true)
        {
            FilePathTextBox.Text = dialog.FileName;
        }
    }

    private void BrowseSound_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Sound files (*.wav;*.mp3)|*.wav;*.mp3|All files (*.*)|*.*",
            Title = "Select Sound File"
        };

        if (dialog.ShowDialog() == true)
        {
            SoundFilePathTextBox.Text = dialog.FileName;
        }
    }

    private void HotkeyTextBox_GotFocus(object sender, RoutedEventArgs e)
    {
        HotkeyHintText.Text = "Press any key combination to capture (even global hotkeys)...";
        HotkeyHintText.Foreground = FindResource("AccentBrush") as System.Windows.Media.Brush;
        
        // Start low-level keyboard hook to capture any key combination
        _keyboardHook.StartCapture();
    }

    private void HotkeyTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        HotkeyHintText.Text = "Click to capture hotkey, or type manually (e.g., Ctrl + Alt + M)";
        HotkeyHintText.Foreground = FindResource("TextMutedBrush") as System.Windows.Media.Brush;
        
        // Stop capturing when focus is lost
        _keyboardHook.StopCapture();
    }

    private void OnHotkeyCaptured(object? sender, HotkeyCapture e)
    {
        // Only capture if at least one modifier is pressed (for meaningful hotkeys)
        if (e.Ctrl || e.Alt || e.Win || e.Shift)
        {
            HotkeyTextBox.Text = e.ToString();
            HotkeyHintText.Text = "Hotkey captured! Press another or click elsewhere to finish.";
            HotkeyHintText.Foreground = FindResource("SuccessBrush") as System.Windows.Media.Brush 
                                        ?? FindResource("AccentBrush") as System.Windows.Media.Brush;
        }
    }

    private void HotkeyClear_Click(object sender, RoutedEventArgs e)
    {
        HotkeyTextBox.Text = string.Empty;
        HotkeyTextBox.Focus();
    }

    private void HotkeyTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // The low-level hook handles capture when modifiers are pressed
        // This handler is now only for manual typing without modifiers
        
        // Get modifiers
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        bool win = (Keyboard.Modifiers & ModifierKeys.Windows) != 0;

        // If any non-shift modifier is pressed, mark as handled (hook will capture it)
        if (ctrl || alt || win)
        {
            e.Handled = true;
        }
        // Otherwise allow normal typing for manual entry
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        // Validate
        if (string.IsNullOrWhiteSpace(NameTextBox.Text))
        {
            MessageBox.Show("Please enter a rule name.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            NameTextBox.Focus();
            return;
        }

        var actionType = (ActionType?)ActionTypeComboBox.SelectedItem ?? ActionType.SimulateHotkey;
        
        switch (actionType)
        {
            case ActionType.ExecuteFile:
                if (string.IsNullOrWhiteSpace(FilePathTextBox.Text))
                {
                    MessageBox.Show("Please specify a file to execute.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                    FilePathTextBox.Focus();
                    return;
                }
                break;
            case ActionType.SimulateHotkey:
                if (string.IsNullOrWhiteSpace(HotkeyTextBox.Text))
                {
                    MessageBox.Show("Please specify a hotkey.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                    HotkeyTextBox.Focus();
                    return;
                }
                break;
            case ActionType.RunCommand:
                if (string.IsNullOrWhiteSpace(CommandTextBox.Text))
                {
                    MessageBox.Show("Please specify a command.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                    CommandTextBox.Focus();
                    return;
                }
                break;
            case ActionType.PlaySound:
                if (string.IsNullOrWhiteSpace(SoundFilePathTextBox.Text))
                {
                    MessageBox.Show("Please specify a sound file.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                    SoundFilePathTextBox.Focus();
                    return;
                }
                break;
        }

        // Build the rule
        var eventType = (TeamsEventType?)EventTypeComboBox.SelectedItem ?? TeamsEventType.PresenceChanged;
        
        Rule = new EventRule
        {
            Id = _existingRuleId ?? Guid.NewGuid().ToString(),
            Name = NameTextBox.Text.Trim(),
            Description = DescriptionTextBox.Text.Trim(),
            IsEnabled = IsEnabledCheckBox.IsChecked ?? true,
            CooldownSeconds = int.TryParse(CooldownTextBox.Text, out int cooldown) ? cooldown : 1,
            IgnoreCooldown = IgnoreCooldownCheckBox.IsChecked ?? false,
            Trigger = new Models.EventTrigger
            {
                EventType = eventType,
                FromStatus = eventType == TeamsEventType.PresenceChanged ? (TeamsPresenceStatus?)FromStatusComboBox.SelectedItem : null,
                ToStatus = eventType == TeamsEventType.PresenceChanged ? (TeamsPresenceStatus?)ToStatusComboBox.SelectedItem : null
            },
            Action = new EventAction
            {
                Name = NameTextBox.Text.Trim(),
                IsEnabled = true,
                ActionType = actionType,
                FilePath = actionType == ActionType.ExecuteFile ? FilePathTextBox.Text : null,
                Arguments = actionType == ActionType.ExecuteFile ? ArgumentsTextBox.Text : null,
                RunAsAdmin = RunAsAdminCheckBox.IsChecked ?? false,
                WaitForExit = WaitForExitCheckBox.IsChecked ?? false,
                Hotkey = actionType == ActionType.SimulateHotkey ? HotkeyDefinition.Parse(HotkeyTextBox.Text) : null,
                HotkeyDelayMs = int.TryParse(HotkeyDelayTextBox.Text, out int delay) ? delay : 100,
                Command = actionType == ActionType.RunCommand ? CommandTextBox.Text : null,
                HideCommandWindow = HideCommandWindowCheckBox.IsChecked ?? true,
                SoundFilePath = actionType == ActionType.PlaySound ? SoundFilePathTextBox.Text : null
            }
        };

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        // Cleanup keyboard hook
        _keyboardHook.HotkeyCaptured -= OnHotkeyCaptured;
        _keyboardHook.Dispose();
        base.OnClosed(e);
    }
}
