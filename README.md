# FocusDock

**A lightweight, local-first Windows 11 desktop productivity assistant.** FocusDock lives neatly on the edge of your desktop and in the system tray so your daily tasks, upcoming deadlines, and native Windows reminders stay immediately accessible without accounts, cloud sync, or clutter.

## Project Introduction

Modern task managers are often heavy browser tabs or team collaboration suites when all an individual needs is a fast, calm place to capture work and stay ahead of deadlines.

FocusDock solves this by providing:

- **Immediate visibility** via a compact floating desktop dashboard (~420 px wide by default) that remembers its screen placement and optional always-on-top pin state.
- **Zero-friction capture** with both an inline dashboard quick-entry box and a customizable system-wide Quick Capture shortcut (`Ctrl+Shift+Space` by default) that works even while the dashboard is hidden.
- **Local-first privacy and speed** powered by an on-device SQLite database and plain JSON preferences under `%LOCALAPPDATA%\FocusDock`, completely offline.

FocusDock is designed for individual Windows 11 users—developers, students, and knowledge workers—who want a fast, unobtrusive personal task assistant that stays out of their way until needed.

---

## Features

All capabilities below reflect the verified v0.7.0 baseline implemented in `src/FocusDock`:

- **Desktop Task Dashboard (`MainWindow`):** Frameless, rounded floating dashboard with default right-edge work-area placement, per-monitor DPI awareness, multi-monitor clamping on display changes, persisted position/dimensions, resize grip, minimize button, and an always-on-top pin toggle.
- **Task Creation & Editing:**
  - Inline dashboard quick-entry box for immediate deadline-free tasks (`MainViewModel.AddQuickTaskCommand`).
  - Dedicated `TaskEditorWindow` for creating and editing tasks with title, optional description, optional deadline date and time, priority (`Low`, `Medium`, `High`), and per-task reminder lead time.
  - Shared input validation and local-time-to-UTC conversion via `TaskInputHelper`.
- **Task Filtering & Progress:** Built-in views for **Today** (no deadline or due later today), **Upcoming**, **Overdue**, **All Open**, and **Completed**, paired with Today's deadline completion progress indicator and open-task count.
- **Task Completion & Management:** One-click completion/reopen toggle (`○` / `✓`), in-place editing, and deletion backed by immediate persistence.
- **SQLite Persistence (`DatabaseService`, `TaskRepository`, `ReminderRepository`):** Forward-only transactional migrations (`PRAGMA user_version = 2`), WAL journaling, 5-second `busy_timeout`, and parameterized SQL queries preserving user task data across upgrades.
- **System Tray & Background Lifetime (`SystemTrayService`):** Branded notification-area icon with `Open Dashboard`, `Quick Add Task`, `Today's Tasks`, `Startup` submenu, `Settings`, `Help & Getting Started`, and `Exit FocusDock`. Closing the dashboard (`×` or `Alt+F4`) hides to the tray by default (configurable in Settings).
- **Single-Instance Activation (`SingleInstanceService`):** User-scoped `Mutex` plus Named Pipe forwarding so relaunching FocusDock activates the existing window instead of opening duplicate processes.
- **Global Quick Add Shortcut (`GlobalHotkeyService`, `QuickAddWindow`):** System-wide Win32 `RegisterHotKey` on a hidden message-only `HwndSource` (works even when hidden or launched with `--start-hidden`), opening a compact top-most Quick Capture popup centered on the active monitor. Shortcut key combinations can be customized in Settings.
- **Windows Startup Integration (`StartupService`):** Current-user `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` registration supporting visible startup or silent tray startup via `--start-hidden`, honoring Windows `StartupApproved` state and reconciling stale Debug/temporary paths safely.
- **Reminder Engine & Native Windows Notifications (`ReminderService`, `NotificationService`):**
  - 15-second `PeriodicTimer` background scheduler with immediate startup scan, sleep/resume rescanning (`SystemEvents.PowerModeChanged`), per-task `ReminderMinutesBefore` (`No reminder`, `At deadline`, or 5/10/15/30/60 minutes before), persistent `ReminderEvents` deduplication queue, and schedule invalidation (`ReminderScheduleVersion`).
  - Native Windows notifications via `Microsoft.WindowsAppSDK` (`AppNotificationManager`) featuring interactive **Mark complete**, **Snooze 10 min**, **Snooze 30 min**, and **Open** actions, plus cold-start notification activation support.
- **Application Settings (`SettingsWindow`, `SettingsService`):** Sectioned preferences UI covering General (Windows startup, start hidden, close behavior, window placement/reset), Appearance (**Dark** and **Light** themes, live window opacity 75%–100%), Task Defaults (default priority and reminder lead time), Keyboard Shortcut customization/reset, Notifications & Reminders toggles (notifications, deadline reminders, notification sound), and About metadata with database path copy.
- **Built-in Help & Getting Started (`HelpWindow`):** Accessible via the header `?` button and tray context menu, providing a 7-section interactive quick-start guide synchronized with the active global shortcut.
- **Installer & Lightweight Publishing:** Framework-dependent `win-x64` publishing (`scripts/publish.ps1`) and Inno Setup 7 installer (`scripts/installer/FocusDock.iss`) with automatic detection and installation of missing `.NET 10 Desktop Runtime (x64)` and `Windows App Runtime 2.7 (x64)` prerequisites.

---

## Technology Stack

- **Language & Runtime:** C# on .NET 10 (`net10.0-windows10.0.19041.0`, `x64`)
- **Desktop UI:** WPF (`UseWPF`) with `WindowsPackageType=None` unpackaged deployment and `System.Windows.Forms.NotifyIcon` (`UseWindowsForms`) for tray integration
- **Architecture & MVVM:** `CommunityToolkit.Mvvm` (`8.4.2`)
- **Database:** SQLite via `Microsoft.Data.Sqlite` (`10.0.16`)
- **Native Windows Notifications:** Windows App SDK (`Microsoft.WindowsAppSDK` `2.7.2`) with runtime bootstrap (`RuntimeBootstrapHelper`)
- **Windows Integration APIs:** Win32 `RegisterHotKey` / `UnregisterHotKey`, multi-monitor APIs, `HKEY_CURRENT_USER` Registry (`Microsoft.Win32`), Named Pipes, and `Mutex`
- **Settings Serialization:** `System.Text.Json`
- **Packaging:** Framework-dependent .NET publish + Inno Setup 7 (`scripts/installer/FocusDock.iss`)

---

## Requirements

### For Users (Running Published / Installed Builds)
- **Operating System:** Windows 11 x64
- **Runtimes:** `.NET 10 Desktop Runtime (Windows x64)` and `Windows App Runtime 2.7 (x64)` (automatically detected, downloaded from official Microsoft links, and installed by `FocusDock-Setup-x64.exe` when missing)

### For Developers
- **Operating System:** Windows 11 x64
- **.NET SDK:** .NET 10 SDK (`global.json` pins `10.0.405` with `latestPatch` roll-forward)
- **Windows App Runtime:** Windows App Runtime 2.7 (`x64`) for local notification runtime testing
- **NuGet Access:** Internet access on first restore (`CommunityToolkit.Mvvm`, `Microsoft.Data.Sqlite`, `Microsoft.WindowsAppSDK`)
- **Optional (Installer Builds):** Inno Setup 7 (`ISCC.exe`) to compile `scripts/installer/FocusDock.iss`

---

## Installation (End Users)

Using `FocusDock-Setup-x64.exe` compiled from `scripts/installer/FocusDock.iss`:

1. Double-click `FocusDock-Setup-x64.exe` and accept the Windows UAC prompt (setup installs into `Program Files\FocusDock` by default and installs any missing runtimes).
2. Choose optional shortcuts and startup behavior during the wizard:
   - **Create a Start Menu shortcut** (enabled by default)
   - **Create a desktop shortcut**
   - **Start FocusDock automatically when signing in to Windows**
3. If `.NET 10 Desktop Runtime (x64)` or `Windows App Runtime 2.7 (x64)` is missing, setup downloads and installs only the missing Microsoft prerequisite(s) automatically (internet connection required only when a prerequisite is missing).
4. Complete the wizard and optionally launch FocusDock immediately.

Note: Uninstalling removes the application files under `Program Files\FocusDock`, installer shortcuts, and `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\FocusDock` while intentionally leaving `%LOCALAPPDATA%\FocusDock\data\focusdock.db` and `settings.json` untouched.

---

## Development Setup

### 1. Clone the repository

```powershell
git clone https://github.com/thanuja-b-sm/FocusDock.git
cd FocusDock
```

### 2. Open the project

Open `C:\Projects\FocusDock` (or `FocusDock.sln`) in your IDE or editor (Visual Studio, VS Code, or Antigravity).

### 3. Restore dependencies and build

```powershell
dotnet restore .\FocusDock.sln
dotnet build .\FocusDock.sln -c Debug
```

To verify the Release build:

```powershell
dotnet build .\FocusDock.sln -c Release --no-restore
```

Or use the provided helper script for Debug build:

```powershell
.\scripts\build.ps1
```

### 4. Run locally

```powershell
dotnet run --project .\src\FocusDock\FocusDock.csproj
```

Or:

```powershell
.\scripts\run.ps1
```

### 5. Publish framework-dependent `win-x64` output

```powershell
.\scripts\publish.ps1
```

Output is written to `artifacts\publish\win-x64`.

### 6. Compile the Inno Setup 7 installer

After running `.\scripts\publish.ps1`:

1. Ensure Inno Setup 7 is installed (for example `%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe` or `C:\Program Files (x86)\Inno Setup 7\ISCC.exe`).
2. Compile `scripts\installer\FocusDock.iss` from Inno Setup IDE or PowerShell:

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe" .\scripts\installer\FocusDock.iss
```

3. The generated setup executable is written to `artifacts\installer\FocusDock-Setup-x64.exe` (~22 MB).

---

## Data Storage

FocusDock stores all user state outside the repository and outside the application installation directory so upgrades or uninstalls never delete personal data:

| Data Type | Path |
|---|---|
| SQLite database (`Tasks`, `ReminderEvents`) | `%LOCALAPPDATA%\FocusDock\data\focusdock.db` |
| Application settings | `%LOCALAPPDATA%\FocusDock\settings.json` |
| Reminder diagnostic log | `%LOCALAPPDATA%\FocusDock\logs\reminder-engine.log` |

---

## Project Structure

```text
FocusDock/
├── src/FocusDock/
│   ├── Data/               SQLite connection, schema migrations, and repositories
│   ├── Models/             Domain models (TaskItem, ReminderEvent, AppSettings)
│   ├── Resources/          Dark/Light theme dictionaries and custom WPF control styles
│   ├── Services/           Tray, startup, hotkeys, reminders, notifications, settings, placement
│   ├── ViewModels/         MainViewModel, TaskCardViewModel, SettingsViewModel
│   ├── Views/              MainWindow, QuickAddWindow, TaskEditorWindow, SettingsWindow, HelpWindow
│   ├── App.xaml(.cs)       Startup orchestration, single-instance wiring, lifecycle management
│   ├── app.manifest        Per-monitor DPI awareness and Windows compatibility manifest
│   └── FocusDock.csproj    Target framework, package pins, build properties
├── docs/                   Architecture, development, baseline scope, and user guide
├── scripts/
│   ├── installer/          Inno Setup 7 script (FocusDock.iss)
│   └── *.ps1               PowerShell build, run, and publish helpers
├── AGENTS.md               Contributor and agent implementation guardrails
├── CHANGELOG.md            Implemented capability history through v0.7.0
├── FocusDock.sln           Visual Studio / .NET solution
└── global.json             Pinned .NET SDK version (10.0.405)
```

For usage instructions, see [docs/USER_GUIDE.md](docs/USER_GUIDE.md). For internal design details, see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).
