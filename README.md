# CyberEventMacro

A Windows WPF application for monitoring Microsoft Teams events and automating actions based on those events.

## Features

- **Teams Event Monitoring**: Monitors Microsoft Teams log files to detect:
  - Presence/status changes (Available, Busy, In a Call, In a Meeting, Do Not Disturb, Away, etc.)
  - Incoming calls
  - Meeting starts/ends
  - New messages and mentions

- **Automated Actions**: When events are detected, execute configurable actions:
  - Execute files/applications
  - Simulate keyboard hotkeys
  - Run shell commands
  - Play sound notifications

- **Dark Theme UI**: Modern dark-themed interface

- **System Tray Integration**: Minimize to system tray for background monitoring

## Requirements

- Windows 10/11
- .NET 8.0 Runtime
- Microsoft Teams (desktop app)

## Building

```bash
cd src/CyberEventMacro
dotnet build
```

## Running

```bash
dotnet run --project src/CyberEventMacro/CyberEventMacro.csproj
```

## Usage

1. **Start Monitoring**: Click the "Start Monitoring" button to begin watching for Teams events
2. **Add Rules**: Use "Add Rule" button or the Quick Templates to create automation rules
3. **Configure Actions**: For each rule, specify:
   - The event type to trigger on
   - Optional conditions (like specific presence status)
   - The action to execute (run file, hotkey, command, or sound)
4. **Minimize to Tray**: Close or minimize the window to keep monitoring in the background

## Configuration

Configuration is stored in `%APPDATA%\CyberEventMacro\config.json`

## Quick Templates

The app includes pre-configured templates for common scenarios:
- Mute system volume when meeting starts
- Unmute when meeting ends
- Trigger hotkey on DND status
- Play sound on mentions
- Launch app when status becomes Available

## License

MIT License