# FocusDock Architecture

This document describes the verified **v0.7.0** architecture of FocusDock (`src/FocusDock`). FocusDock follows a lightweight, local-first WPF MVVM architecture with manual dependency wiring inside `App.xaml.cs` and platform-specific Windows integrations isolated inside dedicated services.

---

## High-Level Architecture Diagram

```mermaid
flowchart TD
    Launch["Windows / User Launch"] --> Bootstrap["RuntimeBootstrapHelper (WinAppSDK 2.7)"]
    Bootstrap --> SingleInstance["SingleInstanceService (Mutex + Named Pipe)"]
    SingleInstance -- "Secondary instance" --> Forward["Forward ACTIVATE or Notification Payload"]
    Forward --> ActivePipe["Primary Instance Named Pipe Server"]
    SingleInstance -- "Primary instance" --> Settings["SettingsService (settings.json) & ThemeService"]
    Settings --> DB["DatabaseService (SQLite WAL + Migrations v1..v2)"]
    DB --> Repos["TaskRepository & ReminderRepository"]
    Repos --> TaskSvc["TaskService"]
    Repos --> ReminderSvc["ReminderService (15s PeriodicTimer + PowerModeChanged)"]
    TaskSvc --> MainVM["MainViewModel"]
    MainVM --> MainWin["MainWindow (WPF Dashboard + WindowPlacementHelper)"]
    MainVM --> QuickAdd["QuickAddWindow"]
    TaskSvc --> Editor["TaskEditorWindow"]
    ReminderSvc --> NotifSvc["NotificationService (AppNotificationManager)"]
    NotifSvc --> TaskSvc
    NotifSvc --> MainWin
    Settings --> SettingsWin["SettingsWindow & SettingsViewModel"]
    AppHelp["HelpWindow"] -. "Opened from Header / Tray" .-> MainWin
    Tray["SystemTrayService (NotifyIcon)"] --> MainWin
    Tray --> QuickAdd
    Tray --> SettingsWin
    Tray --> AppHelp
    Hotkey["GlobalHotkeyService (HWND_MESSAGE + RegisterHotKey)"] --> QuickAdd
    Startup["StartupService (HKCU Run Registry)"] -. "Registers Exe / --start-hidden" .-> Launch
```

---

## 1. Application Startup (`App.xaml.cs`)

`App.Application_Startup` initializes services in strict dependency order so background components are ready before UI or reminder scans run:

1. Sets `ShutdownMode = ShutdownMode.OnExplicitShutdown`.
2. Checks command-line arguments for `--start-hidden`.
3. Initializes unpackaged Windows App Runtime 2.7 dynamic dependencies via `RuntimeBootstrapHelper`.
4. Checks for cold-start Windows notification activation (`NotificationService.TryGetColdStartActivation()`).
5. Acquires user-scoped single-instance ownership via `SingleInstanceService.TryAcquireOwnership()`. Secondary launches forward `ACTIVATE` or notification payloads to the primary instance and exit cleanly.
6. Loads and normalizes `%LOCALAPPDATA%\FocusDock\settings.json` via `SettingsService` and applies the active theme via `ThemeService`.
7. Initializes `DatabaseService` (`focusdock.db`, WAL mode, `busy_timeout = 5000`, transactional migrations up to `PRAGMA user_version = 2`).
8. Constructs `TaskRepository`, `ReminderRepository`, `TaskService`, `ReminderService`, and `NotificationService`.
9. Registers `AppNotificationManager.Default` (subscribing to `NotificationInvoked` before `Register()`). If launched purely for a background notification action (`Mark complete`, `Snooze 10 min`, `Snooze 30 min`), executes it headless and exits without flashing the dashboard.
10. Starts the Named Pipe listener (`SingleInstanceService.StartListening`), constructs and initializes `MainViewModel.InitializeAsync()`, reconciles existing startup registry paths (`StartupService.ReconcileExistingRegistration`), creates `MainWindow`, registers `GlobalHotkeyService`, and initializes `SystemTrayService`.
11. Calls `NotificationService.StartProcessing()` before `ReminderService.Start()` so the initial scan and pending queue drain never miss events.
12. Processes any cold-start notification activation or shows `MainWindow` unless `--start-hidden` succeeded alongside a healthy tray icon.

---

## 2. Single-Instance Management (`SingleInstanceService`)

- Uses a per-user named `Mutex` (`Local\...`) and a user-scoped Named Pipe server.
- Only the primary instance hosts UI, tray icon, global shortcut, database scheduler, and notification manager.
- Secondary launches serialize either `ACTIVATE` or a serialized `NotificationActivationPayload` over the Named Pipe with bounded retry/connection timeout, dispatching activation back onto the primary WPF UI `Dispatcher`.

---

## 3. Background Application Lifetime

- **Close-to-tray (`MainWindow.xaml.cs`, `App.xaml.cs`):** When `CloseAction` is `MinimizeToTray` (default) and the tray icon is active, clicking `×` or pressing `Alt+F4` persists current window bounds and hides `MainWindow` instead of closing the process. If `CloseAction` is `ExitApplication`, closing `MainWindow` triggers orderly shutdown.
- **Tray failure fallback:** If `NotifyIcon` fails to initialize, `App` falls back to `ShutdownMode.OnMainWindowClose` and surfaces a non-blocking warning dialog so FocusDock is never stranded invisibly.
- **Explicit exit & Windows sign-out:** `App.ExitApplicationAsync()` and `OnSessionEnding` close open windows (`MainWindow`, `QuickAddWindow`, `SettingsWindow`, `HelpWindow`), stop `ReminderService` and `NotificationService`, dispose `GlobalHotkeyService`, `SystemTrayService`, and `SingleInstanceService`, and flush window settings.

---

## 4. Main Dashboard (`MainWindow`, `MainViewModel`, `WindowPlacementHelper`)

- **Presentation & state:** `MainViewModel` maintains the in-memory `List<TaskItem>` snapshot, computes `VisibleTasks` (`TaskCardViewModel`), today's deadline progress percentage/label, open task count, and filter headers (`Today`, `Upcoming`, `Overdue`, `All Open`, `Completed`).
- **Multi-monitor & DPI-aware positioning:** `WindowPlacementHelper` enumerates connected displays using Win32 monitor APIs (`MonitorFromRect` / `GetMonitorInfo`), converts between WPF DIPs and physical pixels per monitor, anchors first-launch windows to the right edge of the primary work area, clamps bounds cleanly when monitors disconnect or DPI/resolution changes (`SystemEvents.DisplaySettingsChanged`), and debounces geometry writes during dragging/resizing.
- **Header controls:** Hosts dragging chrome, always-on-top pin toggle (`Topmost`), Help (`?` → `HelpWindow`), Settings (gear → `SettingsWindow`), Minimize, and Close/Hide.

---

## 5. Quick Add Window (`QuickAddWindow`)

- Single active instance managed by `App.OpenQuickAdd()`, usable whether `MainWindow` is visible, minimized, hidden in the tray, or launched with `--start-hidden`.
- Styled dynamically via active Dark/Light theme brushes and centered cleanly on the active monitor (`WindowPlacementHelper.ComputeCenteredOnActiveMonitorBounds`).
- Pre-fills default priority and reminder offset from `AppSettings.TaskDefaults`, shares input validation and local-to-UTC deadline conversion with `TaskEditorWindow` via `TaskInputHelper`, and submits tasks straight into `MainViewModel.AddTaskAsync()` without forcing `MainWindow` visible.

---

## 6. System Tray (`SystemTrayService`)

- Wraps `System.Windows.Forms.NotifyIcon` with a dynamically rendered branded FocusDock icon (`CreateBrandedIcon`) and `ContextMenuStrip`.
- Menu actions:
  - **Open Dashboard** (default double-click action)
  - **Quick Add Task** (dynamically reflects active shortcut or `(Shortcut unavailable)` status)
  - **Today's Tasks** (restores dashboard and selects `Today`)
  - **Startup** submenu (`Start with Windows`, `Show dashboard on startup`)
  - **Settings**
  - **Help & Getting Started**
  - **Exit FocusDock**

---

## 7. Global Hotkey (`GlobalHotkeyService`)

- Creates a hidden message-only native window (`HwndSource` with `HWND_MESSAGE` parent `-3`) on the WPF UI thread so hotkeys operate reliably regardless of `MainWindow` state.
- Registers `RegisterHotKey` with `MOD_NOREPEAT` and configured modifiers/virtual key (default `Ctrl+Shift+Space`: `MOD_CONTROL | MOD_SHIFT`, `VK_SPACE`).
- Supports live re-registration (`TryUpdateShortcut`) and validation from `SettingsViewModel`, rolls back safely on conflict (Win32 error `1409`), surfaces tray warning balloons on conflict, and calls `UnregisterHotKey` + disposes the native handle on exit.

---

## 8. Task Management Flow

1. User triggers inline quick entry (`MainViewModel.AddQuickTaskCommand`), `TaskEditorWindow`, or `QuickAddWindow`.
2. `TaskInputHelper` and `TaskService` trim/validate title length (1–200 chars), description length (<= 2,000 chars), local date/time parsing, and reminder eligibility (tasks without deadlines always clear `ReminderMinutesBefore`).
3. `TaskRepository` executes parameterized SQL (`INSERT` / `UPDATE` / `DELETE`) in SQLite.
4. `TaskService` automatically increments `ReminderScheduleVersion`, clears snoozes when schedules change or tasks complete/reopen, and cancels stale pending `ReminderEvents` in `ReminderRepository`.
5. `MainViewModel` updates its in-memory list and refreshes filtered `VisibleTasks` and progress metrics (including `SyncExternalTaskUpdate` when tasks change from notifications).

---

## 9. SQLite Persistence (`DatabaseService`, `TaskRepository`, `ReminderRepository`)

- Database location: `%LOCALAPPDATA%\FocusDock\data\focusdock.db`.
- Configured with `PRAGMA journal_mode = WAL;` and `PRAGMA busy_timeout = 5000;` on opened connections.
- Schema version is tracked via `PRAGMA user_version` (`CurrentSchemaVersion = 2`):
  - **V1:** Creates `Tasks` (`Id`, `Title`, `Description`, `DueAtUtc`, `Priority`, `IsCompleted`, `CreatedAtUtc`, `UpdatedAtUtc`, `CompletedAtUtc`) and indexes on `IsCompleted` and `DueAtUtc`.
  - **V2 (forward-only transactional migration):** Adds `ReminderMinutesBefore`, `SnoozedUntilUtc`, and `ReminderScheduleVersion` to `Tasks` (leaving existing tasks with `NULL` reminders), creates `ReminderEvents` (`Id`, `TaskId`, `EventType`, `ScheduledAtUtc`, `CreatedAtUtc`, `Status`, `DeduplicationKey` `UNIQUE`) with status/task indexes.
- Refuses to downgrade if a newer schema version is detected (`existingVersion > CurrentSchemaVersion`).

---

## 10. Reminder and Notification Flow

1. **Scheduling (`ReminderService`):** Runs an immediate scan at startup, repeats every 15 seconds via `PeriodicTimer`, and listens to `SystemEvents.PowerModeChanged` (`Resume`) under a `SemaphoreSlim` scan lock. Queries active deadline tasks directly from SQLite and generates deduplicated `Pending` events (`UpcomingDeadline`, `DeadlineReached`, `SnoozedReminder`).
2. **Delivery (`NotificationService`):** Reacts to `ReminderService.ReminderEventGenerated`, drains `Pending` events on startup, and runs a 30-second catch-up check under a single-consumer `SemaphoreSlim`.
3. Builds native Windows notifications (`AppNotificationBuilder`) honoring `NotificationsEnabled` and `SoundEnabled` (`AppNotificationSoundEvent.Default` vs `Silent`) with action buttons (`Mark complete`, `Snooze 10 min`, `Snooze 30 min`). Marks events `Delivered` only after `Show()` succeeds.
4. Diagnostics are appended to `%LOCALAPPDATA%\FocusDock\logs\reminder-engine.log` via `ReminderDiagnosticLogger`.

---

## 11. Settings Management (`SettingsService`, `AppSettings`, `SettingsWindow`)

- Stored as camelCase indented JSON in `%LOCALAPPDATA%\FocusDock\settings.json`.
- Missing, empty, or corrupted JSON files fall back gracefully to normalized defaults without blocking launch; writes are serialized cleanly (`Lock`).
- Contains six sections: `Window`, `Startup`, `Appearance`, `TaskDefaults`, `Shortcut`, and `Notifications`.
- `SettingsViewModel` applies window placement/opacity/topmost, theme switching (`Theme.xaml` / `Theme.Light.xaml`), startup registry sync, reminder service start/stop, hotkey updates, and tray state updates live without restarting FocusDock.

---

## 12. Windows Startup Integration (`StartupService`)

- Registers only the current Windows user at `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run` under value `FocusDock` (`"<exe>"` or `"<exe>" --start-hidden`), respecting Windows `StartupApproved\Run` status and the 260-character command-line limit.
- Rejects host runners (`dotnet.exe`, `powershell.exe`, `pwsh.exe`, `cmd.exe`, `wscript.exe`, `cscript.exe`), refuses to overwrite a valid installed/Release target with a `\bin\Debug\` or `\Temp\` path during `ReconcileExistingRegistration`, prefers `%ProgramFiles%\FocusDock\FocusDock.exe` (or `%LOCALAPPDATA%\Programs\FocusDock\FocusDock.exe`) if installed when invoked from Debug/Temp, and cleans up legacy `FocusDock.lnk` files in the Startup folder.
- Coordinated with [scripts/installer/FocusDock.iss](../scripts/installer/FocusDock.iss) for optional `startup` task registration on install and clean `Run\FocusDock` removal on uninstall.

---

## Layer Summary

- **Resources (`Resources/`):** `Theme.xaml` (Dark), `Theme.Light.xaml` (Light), `Styles.xaml` (scrollbars, progress bar, modern `TextBox`, `ComboBox`, `DatePicker`, toggle switch, checkboxes, buttons).
- **Models (`Models/`):** `TaskItem`, `TaskPriority`, `ReminderEvent`, `AppSettings` and nested settings classes.
- **Data (`Data/`):** `DatabaseService`, `TaskRepository`, `ReminderRepository`.
- **Services (`Services/`):** `TaskService`, `TaskInputHelper`, `SettingsService`, `ThemeService`, `WindowPlacementHelper`, `SingleInstanceService`, `SystemTrayService`, `StartupService`, `GlobalHotkeyService`, `ReminderService`, `NotificationService`, `RuntimeBootstrapHelper`, `ReminderDiagnosticLogger`.
- **ViewModels (`ViewModels/`):** `MainViewModel`, `TaskCardViewModel`, `SettingsViewModel`.
- **Views (`Views/`):** `MainWindow`, `QuickAddWindow`, `TaskEditorWindow`, `SettingsWindow`, `HelpWindow`.
