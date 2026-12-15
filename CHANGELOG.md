# Changelog

All notable implemented capabilities of **FocusDock** are summarized below.

## v1.0.1 — Stability and Reliability Update

### Reliability
- Report settings save failures clearly in the Settings window or application warning dialog.
- Preserve unreadable or invalid existing settings files and block writes until the settings can be loaded successfully.
- Validate local deadlines that fall in daylight-saving clock-change gaps and ask the user to choose a valid time.

### Documentation
- Clarified the current architecture version and marked the original baseline scope as historical.
- Documented the installer’s HKCU behavior when setup is elevated with a separate administrator account.

## v1.0.0 — First Stable Public Release

### Installer, Packaging & Release Finalization
- Added lightweight framework-dependent Windows `x64` publishing in `scripts/publish.ps1` (`artifacts\publish\win-x64`) excluding debug symbols and duplicate framework runtimes.
- Created the Inno Setup 7 installer (`scripts/installer/FocusDock.iss`, output `FocusDock-Setup-x64.exe`, ~21.8 MB) installing into `Program Files\FocusDock` under publisher **Junox Labs**.
- Added automatic prerequisite detection and silent official Microsoft installation for missing **`.NET 10 Desktop Runtime (Windows x64)`** and **`Windows App Runtime 2.7 (Windows x64)`** packages.
- Added multi-size branded application icon (`src/FocusDock/Resources/FocusDock.ico`) embedded into `FocusDock.exe`, Windows shortcuts, and Setup.
- Updated `StartupService` fallback detection for `Program Files\FocusDock` installations while preserving user SQLite databases and settings across upgrades and uninstalls.
- Finalized application version metadata to `1.0.0` (`FocusDock.csproj`, `FocusDock.iss`, `SettingsViewModel`) and added MIT `LICENSE`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SECURITY.md`, and `THIRD_PARTY_NOTICES.md` for public open-source release.

---

## v0.7.0 — Feature Complete Foundation

### Core Task Management & Dashboard (v0.1.0 Baseline)
- Created the compact `.NET 10` WPF desktop dashboard (`MainWindow`) anchored to the right side of the work area with `CommunityToolkit.Mvvm` data binding.
- Implemented inline quick-entry task creation and full `TaskEditorWindow` support for titles, optional descriptions, optional local date/time deadlines (stored as UTC), and priorities (`Low`, `Medium`, `High`).
- Added task filtering (`Today`, `Upcoming`, `Overdue`, `All Open`, `Completed`), task completion/reopening, editing, deletion, and Today's deadline completion progress indicator.
- Established local SQLite persistence (`Microsoft.Data.Sqlite`) at `%LOCALAPPDATA%\FocusDock\data\focusdock.db` using WAL journaling and parameterized repositories.

### Desktop Experience & Window Management
- Added persistent window geometry (`Left`, `Top`, `Width`, `Height`) and always-on-top preference persisted debounced and on exit to `%LOCALAPPDATA%\FocusDock\settings.json`.
- Implemented an always-on-top pin/unpin toggle in the dashboard header.
- Built `WindowPlacementHelper` for multi-monitor enumeration, taskbar/work-area bounds checking, per-monitor DPI handling, display-change clamping, and safe off-screen recovery.

### System Tray & Application Lifecycle
- Added `SystemTrayService` using `System.Windows.Forms.NotifyIcon` with a branded FocusDock icon and context menu (`Open Dashboard`, `Quick Add Task`, `Today's Tasks`, `Exit FocusDock`).
- Switched `App` lifecycle to `ShutdownMode.OnExplicitShutdown` with close-to-tray behavior on `×` and `Alt+F4`, graceful fallback to normal window close if tray initialization fails, and clean Windows session-ending shutdown.
- Implemented `SingleInstanceService` using a user-scoped `Mutex` and Named Pipe IPC so subsequent launches activate the running instance instead of spawning duplicates.

### Automatic Windows Startup Integration
- Added `StartupService` to manage current-user startup registration under `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run` (`FocusDock`).
- Added `--start-hidden` command-line support so automatic startup can launch silently into the system tray while preloading tasks cleanly.
- Added the `Startup` submenu (`Start with Windows`, `Show dashboard on startup`) to the tray menu, honoring Windows `StartupApproved` state and reconciling stale or Debug paths on startup.

### Global Quick Add & Keyboard Shortcuts
- Added `GlobalHotkeyService` registering Win32 `RegisterHotKey` (`Ctrl+Shift+Space` by default) on a hidden message-only `HwndSource` (`HWND_MESSAGE`) so capture works across all apps and while hidden in the tray.
- Created the dedicated floating `QuickAddWindow` popup centered on the active monitor without altering `MainWindow` visibility or placement.
- Extracted shared parsing, validation, and local-to-UTC deadline logic into `TaskInputHelper`.

### Reminder Engine & Scheduling
- Implemented forward-only SQLite migration to schema version `2`, adding `ReminderMinutesBefore`, `SnoozedUntilUtc`, and `ReminderScheduleVersion` columns to `Tasks` plus the `ReminderEvents` queue table with unique `DeduplicationKey`.
- Built `ReminderService` with a 15-second `PeriodicTimer`, immediate startup scan, `SystemEvents.PowerModeChanged` sleep/resume recovery, overdue-before-deadline handling, persistent snoozing, schedule invalidation on task edits/deletions/completions, and diagnostic logging (`%LOCALAPPDATA%\FocusDock\logs\reminder-engine.log`).
- Added reminder lead-time selection (`No reminder`, `At deadline`, 5/10/15/30/60 minutes before) to both `TaskEditorWindow` and `QuickAddWindow`.

### Native Windows Notifications
- Integrated `Microsoft.WindowsAppSDK` (`2.7.2`) in unpackaged mode via `RuntimeBootstrapHelper` and `NotificationService`.
- Added native Windows notifications for `UpcomingDeadline`, `DeadlineReached`, and `SnoozedReminder` events with interactive **Mark complete**, **Snooze 10 min**, **Snooze 30 min**, and **Open** actions.
- Added cold-start notification activation detection (`AppInstance.GetCurrent().GetActivatedEventArgs()`), background-only action handling without unnecessarily flashing the dashboard, and active-instance activation forwarding over Named Pipes.

### Settings, UI Polish & Built-in Help
- Added `SettingsWindow` and `SettingsViewModel` (accessible from the dashboard gear button and tray menu) with General, Appearance, Task Defaults, Keyboard Shortcut, Notifications & Reminders, and About sections.
- Added dynamic **Dark** and **Light** theme dictionaries (`Theme.xaml`, `Theme.Light.xaml`, `ThemeService`) and live dashboard opacity (`75%`–`100%`).
- Added interactive shortcut recording, validation, conflict reporting, and default reset in Settings.
- Refined dashboard scrollbars, task cards, progress card, and redesigned `QuickAddWindow` and `TaskEditorWindow` controls (including custom `TextBox`, `ComboBox`, `DatePicker`, and time input padding alignment).
- Created `HelpWindow` (`?` header button and tray menu item `Help & Getting Started`) with a 7-section beginner user guide.
- Updated `installer/FocusDock.iss` with optional per-user Windows startup task registration and clean startup registry removal on uninstall.
