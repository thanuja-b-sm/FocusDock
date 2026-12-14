# FocusDock architecture

## Runtime flow

1. `App.xaml.cs` acquires a user-scoped `Mutex` via `SingleInstanceService`. If another instance is already running, it sends an `ACTIVATE` command over a user-scoped Named Pipe and exits immediately.
2. `SingleInstanceService` starts listening for `ACTIVATE` requests on the Named Pipe.
3. `SettingsService` loads window geometry, always-on-top, and `ShowDashboardOnStartup` preferences from `%LOCALAPPDATA%\FocusDock\settings.json`.
4. `DatabaseService` creates the LocalAppData folder and runs forward-only transactional SQLite migrations (`PRAGMA user_version = 2`), opening every connection with `PRAGMA busy_timeout = 5000` and WAL mode.
5. `TaskRepository` and `ReminderRepository` perform parameterized SQLite operations.
6. `TaskService` applies task validation/normalization and coordinates schedule/snooze invalidation on task edits, completions, reopenings, and deletions.
7. `MainViewModel` loads tasks idempotently once during startup (`InitializeAsync`), applies the selected view filter, and exposes commands to the dashboard.
8. `ReminderService` starts in the primary instance (visible or `--start-hidden`), runs an immediate startup scan and a 15-second `PeriodicTimer`, listens to `SystemEvents.PowerModeChanged` for sleep/resume recovery, persists deduplicated events in `ReminderEvents`, supports snoozing (`SnoozeTaskAsync`), and writes diagnostics to `%LOCALAPPDATA%\FocusDock\logs\reminder-engine.log`.
9. `RuntimeBootstrapHelper` initializes the unpackaged Windows App Runtime 2.7 dynamic dependency (`Microsoft.WindowsAppSDK` `2.7.2`, falling back to compatible `2.7.x` servicing builds if present).
10. `NotificationService` subscribes to `AppNotificationManager.Default.NotificationInvoked`, calls `Register()`, inspects `AppInstance.GetCurrent().GetActivatedEventArgs()` for cold-start `ExtendedActivationKind.AppNotification` launches, consumes `Pending` events from `ReminderService`, shows native Windows notifications via `AppNotificationBuilder`, marks events `Delivered` only after `Show()` succeeds, and handles `Mark complete`, `Snooze 10 min`, `Snooze 30 min`, and `Open` actions (including cold-start headless execution for background actions and Named Pipe forwarding via `SingleInstanceService` when an instance is already running).
11. `StartupService` manages optional current-user Windows startup registration in `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run` (`FocusDock`).
12. `MainWindow` displays the view model, restores/persists multi-monitor DPI-aware bounds via `WindowPlacementHelper`, and handles WPF-specific window/dialog interactions.
13. `GlobalHotkeyService` registers the default global keyboard shortcut (`Ctrl+Shift+Space`) via Win32 `RegisterHotKey` on a hidden message-only `HwndSource` (`HWND_MESSAGE`) so it works regardless of whether `MainWindow` is visible or `--start-hidden` was used.
14. `SystemTrayService` creates the notification-area icon and context menu (`Open Dashboard`, `Quick Add Task (Ctrl+Shift+Space)`, `Today's Tasks`, `Startup`, `Exit FocusDock`), and `App` runs with `ShutdownMode.OnExplicitShutdown`. When `--start-hidden` is passed and tray initialization succeeds, `MainWindow` stays hidden until restored from the tray or activated by a second launch.

## Global shortcut and Quick Add

- **GlobalHotkeyService**: Uses `RegisterHotKey` with `MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT` and `VK_SPACE` (`Ctrl+Shift+Space`) bound to an `HWND_MESSAGE` `HwndSource` on the WPF UI thread (`WM_HOTKEY`). If another application already owns the shortcut, FocusDock leaves normal dashboard and tray functionality intact, marks the tray menu item as `Quick Add Task (Shortcut unavailable)`, and surfaces a non-blocking tray warning balloon. On shutdown, `GlobalHotkeyService.Dispose()` calls `UnregisterHotKey`, removes the `HwndSource` hook, and disposes the native handle.
- **QuickAddWindow**: A single-instance, top-most dark capture popup (`QuickAddWindow.xaml`) centered on the active monitor (`WindowPlacementHelper.ComputeCenteredOnActiveMonitorBounds`). Re-triggering the shortcut or tray `Quick Add Task` focuses the existing popup instead of opening duplicates.
- **Task data flow & tray integration**: Both `GlobalHotkeyService` and `SystemTrayService`'s `Quick Add Task` action invoke `App.OpenQuickAdd()`, which submits created `TaskItem`s through `MainViewModel.AddTaskAsync()` → `TaskService` → `TaskRepository` → SQLite without forcing a hidden `MainWindow` open. Input parsing and local-to-UTC deadline conversion are shared with `TaskEditorWindow` via `TaskInputHelper`.

## Application lifecycle and tray integration

- **Close-to-tray**: Clicking the dashboard close button (`X`) or pressing `Alt+F4` saves window geometry and hides `MainWindow` instead of terminating the process (unless tray initialization failed, in which case `App` falls back to `ShutdownMode.OnMainWindowClose`).
- **Minimize**: Clicking the minimize button minimizes `MainWindow` to the taskbar normally.
- **Restore**: Double-clicking the tray icon, selecting `Open Dashboard` / `Quick Add Task` / `Today's Tasks`, or launching a second instance restores and focuses the existing `MainWindow`, preserving saved geometry and `Topmost` state.
- **Explicit exit**: Selecting `Exit FocusDock` from the tray menu (or Windows shutdown/sign-out via `OnSessionEnding`) closes `MainWindow`, flushes settings, disposes `SystemTrayService`, cancels the Named Pipe server, and releases the single-instance `Mutex`.

## Windows startup integration

- **Registry mechanism**: `StartupService` registers only the current user (`HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`, value name `FocusDock`) using the validated, quoted `Environment.ProcessPath` executable path (`<= 260` characters) and never modifies unrelated registry values.
- **Tray menu options**: The tray `Startup` submenu exposes checkable `Start with Windows` (reflecting actual Windows registry state and honoring Windows Settings / Task Manager `StartupApproved` disablement) and `Show dashboard on startup` (persisted in `settings.json`, defaulting to `true`).
- **Visible vs. hidden startup**: Enabling `Show dashboard on startup` registers `"<exe>"` (dashboard opens on sign-in); disabling it registers `"<exe>" --start-hidden` (starts into the system tray with tasks preloaded and the dashboard hidden, falling back to showing the window if tray initialization fails). Manual launches without `--start-hidden` always show the dashboard.
- **Removal & Phase 8 installer note**: Disabling `Start with Windows` removes only the `FocusDock` value from `HKCU\...\Run` while preserving `ShowDashboardOnStartup`. In Phase 8 (Windows installer and packaging), `installer\FocusDock.iss` must also remove any `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\FocusDock` startup entry on uninstall and support installer-level startup integration if desired.

## Layers

- **Resources** — `Theme.xaml` (Dark), `Theme.Light.xaml` (Light), and `Styles.xaml` providing dynamic-resource custom control templates (slim scrollbars, modern `ComboBox`, `DatePicker`, `TextBox`, `ProgressBar`, and toggle switches).
- **Models** — `TaskItem`, `TaskPriority`, `ReminderEvent`, and `AppSettings` (window, startup, appearance, task defaults, shortcut, and notification preferences).
- **Data** — database connection setup and SQL repository operations.
- **Services** — task validation, settings persistence, theme switching, window placement/opacity, startup, tray, global hotkey, reminder scheduling, and Windows notification delivery.
- **ViewModels** — `MainViewModel`, `TaskCardViewModel`, and `SettingsViewModel` for UI state, filtering, progress calculations, and commands.
- **Views** — `MainWindow`, `QuickAddWindow`, `TaskEditorWindow`, and `SettingsWindow`.

## Data storage

The SQLite database is stored at:

`%LOCALAPPDATA%\FocusDock\data\focusdock.db`

The database is not stored under the project folder or installation directory. Current schema version is recorded with SQLite `PRAGMA user_version`.

## Windows App Runtime deployment notes (Phase 8 preparation)

- FocusDock uses `Microsoft.WindowsAppSDK` `2.7.2` with `<WindowsPackageType>None</WindowsPackageType>` (unpackaged framework-dependent mode), because `AppNotificationManager` depends on the Windows App Runtime framework and `Singleton` packages (`MicrosoftCorporationII.WinAppRuntime.Singleton`) for unpackaged notification registration and COM activation.
- Target machines (and the Phase 8 Inno Setup installer in `installer\FocusDock.iss`) must ensure the Windows App Runtime 2.7 (`x64`) redistributable / MSIX framework, main, and singleton packages are installed so notifications and cold-start notification activation work reliably.

Do not put these features into the task repository or directly into the dashboard view model. Keep platform-specific code isolated behind services.
