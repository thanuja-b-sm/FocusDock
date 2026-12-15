# FocusDock

**A lightweight Windows desktop task dashboard.** FocusDock is a local-first WPF application designed to sit on the right side of your Windows desktop and make today's work, upcoming deadlines, and overdue tasks easy to see.

## Baseline 0.1.0

This repository contains the first working foundation for FocusDock:

- WPF desktop shell with Dark/Light themes, adjustable opacity, persistent multi-monitor geometry, always-on-top pin control, Settings window (`%LOCALAPPDATA%\FocusDock\settings.json`), and built-in Help & Getting Started guide.
- Global Quick Capture shortcut (customizable, default `Ctrl+Shift+Space`) and redesigned `QuickAddWindow` popup accessible even when the dashboard is hidden.
- System tray integration (`Open Dashboard`, `Quick Add Task`, `Today's Tasks`, `Startup`, `Settings`, `Help & Getting Started`, `Exit FocusDock`) with configurable close-to-tray or exit behavior.
- Optional current-user Windows startup integration (`HKCU\...\Run`) supporting visible or `--start-hidden` background tray launch.
- User-scoped single-instance enforcement with Named Pipe activation of the running dashboard.
- Inline quick-add for tasks without a deadline.
- Task creation and editing with optional date, time, priority, and per-task reminder lead time.
- Background reminder scheduling engine (`ReminderService`) with SQLite `ReminderEvents` queue, snoozing, restart recovery, and Windows sleep/resume rescanning.
- Native Windows notifications (`Microsoft.WindowsAppSDK` `2.7.2`) with `Mark complete`, `Snooze 10 min`, `Snooze 30 min`, notification-body task opening, and cold-start activation support.
- Complete, reopen, and delete tasks.
- Today, Upcoming, Overdue, All Open, and Completed views.
- Today's deadline completion progress.
- Local SQLite persistence under `%LOCALAPPDATA%\FocusDock\data`.
- MVVM structure using CommunityToolkit.Mvvm.

## Requirements

- Windows 11 x64
- .NET 10 SDK (the repository pins SDK 10.0.405 with `latestPatch` roll-forward)
- Windows App Runtime 2.7 (`x64`) for native Windows notifications
- Internet access on first build to restore NuGet packages

## Open the project

Open `C:\Projects\FocusDock` in Antigravity or VS Code. The solution is `FocusDock.sln`.

## Build and run

From the repository root in PowerShell:

```powershell
dotnet restore .\FocusDock.sln
dotnet build .\FocusDock.sln -c Debug
dotnet run --project .\src\FocusDock\FocusDock.csproj
```

Or use the supplied scripts:

```powershell
.\scripts\build.ps1
.\scripts\run.ps1
```

The first launch creates the SQLite database automatically. The data directory is:

```text
%LOCALAPPDATA%\FocusDock\data\focusdock.db
```

The database is intentionally stored outside the project and installation directories so future updates do not overwrite personal tasks.

## Publish a self-contained Windows build

```powershell
.\scripts\publish.ps1
```

The published files are written to `artifacts\publish\win-x64`. The publish output includes the .NET runtime and is intended for the Inno Setup script in `installer\FocusDock.iss`.

Compile the installer after publishing by opening `installer\FocusDock.iss` in Inno Setup and selecting **Build → Compile**.

## Project structure

```text
FocusDock/
├── src/FocusDock/
│   ├── Data/          SQLite database and repository
│   ├── Models/        Task model and priority enum
│   ├── Services/      Task business logic
│   ├── ViewModels/    MVVM presentation logic
│   ├── Views/         WPF windows
│   ├── Resources/     Theme and control styles
│   ├── App.xaml       WPF application resources
│   └── FocusDock.csproj
├── docs/              Architecture and implementation notes
├── installer/         Inno Setup definition
└── scripts/           Build, run, and publish helpers
```

## Development rules

See `AGENTS.md` for the working rules intended for Antigravity and future contributors. See `docs/BASELINE_SCOPE.md` before expanding the feature set.
