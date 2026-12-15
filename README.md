# FocusDock

**Publisher:** Junox Labs

A lightweight Windows desktop productivity assistant that helps users manage tasks, deadlines, and reminders without leaving their desktop.

---

## Main Features

- **Floating Desktop Dashboard:** Compact WPF panel (~420 px wide) with right-edge default placement, multi-monitor and per-monitor DPI awareness, remembered screen geometry, resize grip, minimize control, and an always-on-top pin toggle.
- **Quick Task Entry:** Fast inline dashboard input for immediate deadline-free tasks (`Today`) alongside a dedicated Quick Capture popup (`QuickAddWindow`).
- **Task Management:** Full create, edit, complete/reopen, and delete support with optional descriptions, priorities (`Low`, `Medium`, `High`), Today/Upcoming/Overdue/All Open/Completed filter views, and Today's deadline completion progress indicator.
- **Deadlines and Reminders:** Local date/time deadlines stored safely in UTC with a background `ReminderService` scanner (`15s` interval + sleep/resume recovery), per-task lead times (`No reminder`, `At deadline`, or 5/10/15/30/60 minutes before), and persistent snoozing.
- **Global Quick Add Shortcut:** System-wide `Ctrl+Shift+Space` shortcut (customizable in Settings) powered by Win32 `RegisterHotKey` so you can capture tasks from any window, even when the dashboard is hidden.
- **System Tray Integration:** Branded notification-area icon with `Open Dashboard`, `Quick Add Task`, `Today's Tasks`, `Startup` submenu, `Settings`, `Help & Getting Started`, and `Exit FocusDock`. Clicking `×` or pressing `Alt+F4` hides FocusDock to the tray by default, with single-instance Named Pipe activation.
- **Windows Startup Support:** Optional per-user `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` integration supporting normal dashboard launch or silent tray launch (`--start-hidden`).
- **Native Windows Notifications:** Interactive Windows App SDK (`2.7.2`) alerts supporting **Mark complete**, **Snooze 10 min**, **Snooze 30 min**, notification-body task opening, and cold-start activation.
- **Customizable Settings, Themes, and Help:** Dedicated Settings window with General preferences, live **Dark** and **Light** themes, dashboard opacity (`75%`–`100%`), task defaults, global shortcut customization, notification toggles, and a built-in 7-section **Help & Getting Started** guide.
- **Local SQLite Data Storage:** Offline-first persistence under `%LOCALAPPDATA%\FocusDock\data\focusdock.db` (`PRAGMA user_version = 2`, WAL mode) and `%LOCALAPPDATA%\FocusDock\settings.json`, kept separate from the installation folder so upgrades and uninstalls never delete user data.

---

## Screenshots

*Screenshots of the FocusDock desktop dashboard (Dark & Light themes) and Quick Capture popup will be added here.*

---

## Download

Download the latest Windows x64 installer (`FocusDock-Setup-x64.exe`, ~22 MB) from the [GitHub Releases](https://github.com/thanuja-b-sm/FocusDock/releases) page.

- **System Requirement:** Windows 11 x64

---

## Installation

1. Download **`FocusDock-Setup-x64.exe`** from the [latest release](https://github.com/thanuja-b-sm/FocusDock/releases).
2. Run the setup executable and approve the administrator prompt (installs into `C:\Program Files\FocusDock` by default).
3. Follow the installation wizard and choose optional Start Menu shortcut, Desktop shortcut, and Windows startup preferences.
4. Launch **FocusDock**.

> **Automatic Prerequisites:** FocusDock uses a lightweight framework-dependent package. If **`.NET 10 Desktop Runtime (Windows x64)`** or **`Windows App Runtime 2.7 (Windows x64)`** is missing on your PC, the installer automatically downloads and installs only the missing Microsoft component(s). Internet access is required during installation only when a dependency is missing.

Uninstalling FocusDock removes application files, installer shortcuts, and the installer-created Windows startup entry while preserving `%LOCALAPPDATA%\FocusDock\data\focusdock.db` and `%LOCALAPPDATA%\FocusDock\settings.json`.

---

## Technology Stack

- **Language & Runtime:** C# on .NET 10 (`net10.0-windows10.0.19041.0`, `x64`)
- **UI Framework:** WPF (`UseWPF`) with `System.Windows.Forms.NotifyIcon` (`UseWindowsForms`)
- **MVVM Toolkit:** `CommunityToolkit.Mvvm` `8.4.2`
- **Database:** SQLite via `Microsoft.Data.Sqlite` `10.0.16`
- **Notifications:** Microsoft Windows App SDK (`2.7.2`, unpackaged mode)
- **Settings Persistence:** `System.Text.Json`
- **Windows Integration:** Win32 `RegisterHotKey`, multi-monitor APIs, `HKCU` Registry, Named Pipes, `Mutex`
- **Installer:** Inno Setup 7 (`scripts/installer/FocusDock.iss`)

---

## Development Setup

### Prerequisites

- Windows 11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`global.json` pins `10.0.405` with `latestPatch` roll-forward)
- Windows App Runtime 2.7 (`x64`) for local notification runtime testing
- [Inno Setup 7](https://jrsoftware.org/isinfo.php) (`ISCC.exe`) *(optional, for compiling the installer)*

### Build & Run from Source

1. **Clone the repository:**

   ```powershell
   git clone https://github.com/thanuja-b-sm/FocusDock.git
   cd FocusDock
   ```

2. **Restore dependencies and build:**

   ```powershell
   dotnet restore .\FocusDock.sln
   dotnet build .\FocusDock.sln -c Debug --no-restore
   dotnet build .\FocusDock.sln -c Release --no-restore
   ```

3. **Run the application:**

   ```powershell
   dotnet run --project .\src\FocusDock\FocusDock.csproj
   ```

   Helper scripts `.\scripts\build.ps1` and `.\scripts\run.ps1` are also provided.

4. **Publish and build the installer:**

   ```powershell
   .\scripts\publish.ps1
   & "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe" .\scripts\installer\FocusDock.iss
   ```

   Published files are written to `artifacts\publish\win-x64` and the compiled installer is written to `artifacts\installer\FocusDock-Setup-x64.exe`.

For user instructions, see [docs/USER_GUIDE.md](docs/USER_GUIDE.md). For architecture and developer details, see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

---

## Project Structure

```text
FocusDock/
├── src/FocusDock/
│   ├── Data/               SQLite connection, migrations, and repositories
│   ├── Models/             TaskItem, ReminderEvent, TaskPriority, AppSettings
│   ├── Resources/          Dark/Light themes, control styles, and FocusDock.ico
│   ├── Services/           Tray, startup, hotkeys, reminders, notifications, settings, placement
│   ├── ViewModels/         MainViewModel, TaskCardViewModel, SettingsViewModel
│   ├── Views/              MainWindow, QuickAddWindow, TaskEditorWindow, SettingsWindow, HelpWindow
│   ├── App.xaml(.cs)       Startup orchestration, single-instance IPC, lifecycle management
│   ├── app.manifest        Per-monitor DPI awareness and Windows compatibility manifest
│   └── FocusDock.csproj    Project configuration and pinned NuGet dependencies
├── docs/                   Architecture, development, baseline scope, and user guide
├── scripts/
│   ├── installer/          Inno Setup 7 installer script (FocusDock.iss)
│   └── *.ps1               PowerShell build, run, and publish helpers
├── AGENTS.md               Contributor and agent implementation guidelines
├── CHANGELOG.md            Implemented version history
├── CODE_OF_CONDUCT.md      Contributor Covenant Code of Conduct
├── CONTRIBUTING.md         Contributor workflow and PR guidelines
├── LICENSE                 MIT License (Junox Labs)
├── SECURITY.md             Vulnerability reporting policy
├── THIRD_PARTY_NOTICES.md  Third-party dependency attributions
├── FocusDock.sln           .NET solution file
└── global.json             Pinned .NET 10 SDK configuration
```

---

## Project Information

- **License:** Released under the [MIT License](LICENSE) (`Copyright (c) 2026 Junox Labs`).
- **Third-Party Notices:** See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
- **Contributing:** See [CONTRIBUTING.md](CONTRIBUTING.md) and [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md).
- **Security:** Please report vulnerabilities privately per [SECURITY.md](SECURITY.md).
- **Changelog & Releases:** See [CHANGELOG.md](CHANGELOG.md) and [GitHub Releases](https://github.com/thanuja-b-sm/FocusDock/releases).
