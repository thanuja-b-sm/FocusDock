# FocusDock architecture

## Runtime flow

1. `App.xaml.cs` acquires a user-scoped `Mutex` via `SingleInstanceService`. If another instance is already running, it sends an `ACTIVATE` command over a user-scoped Named Pipe and exits immediately.
2. `SingleInstanceService` starts listening for `ACTIVATE` requests on the Named Pipe.
3. `SettingsService` loads window geometry and always-on-top preferences from `%LOCALAPPDATA%\FocusDock\settings.json`.
4. `DatabaseService` creates the LocalAppData folder and initializes the SQLite schema.
5. `TaskRepository` performs parameterized SQLite operations.
6. `TaskService` applies basic task validation and delegates persistence.
7. `MainViewModel` loads tasks, applies the selected view filter, and exposes commands to the dashboard.
8. `MainWindow` displays the view model, restores/persists multi-monitor DPI-aware bounds via `WindowPlacementHelper`, and handles WPF-specific window/dialog interactions.
9. `SystemTrayService` creates the notification-area icon and context menu (`Open Dashboard`, `Quick Add Task`, `Today's Tasks`, `Exit FocusDock`), and `App` runs with `ShutdownMode.OnExplicitShutdown`.

## Application lifecycle and tray integration

- **Close-to-tray**: Clicking the dashboard close button (`X`) or pressing `Alt+F4` saves window geometry and hides `MainWindow` instead of terminating the process (unless tray initialization failed, in which case `App` falls back to `ShutdownMode.OnMainWindowClose`).
- **Minimize**: Clicking the minimize button minimizes `MainWindow` to the taskbar normally.
- **Restore**: Double-clicking the tray icon, selecting `Open Dashboard` / `Quick Add Task` / `Today's Tasks`, or launching a second instance restores and focuses the existing `MainWindow`, preserving saved geometry and `Topmost` state.
- **Explicit exit**: Selecting `Exit FocusDock` from the tray menu (or Windows shutdown/sign-out via `OnSessionEnding`) closes `MainWindow`, flushes settings, disposes `SystemTrayService`, cancels the Named Pipe server, and releases the single-instance `Mutex`.

## Layers

- **Models** — `TaskItem` and `TaskPriority` represent stored task data.
- **Data** — database connection setup and SQL repository operations.
- **Services** — task validation and business operations.
- **ViewModels** — UI state, filtering, progress calculations, and commands.
- **Views** — XAML windows and thin WPF event handling.

## Data storage

The SQLite database is stored at:

`%LOCALAPPDATA%\FocusDock\data\focusdock.db`

The database is not stored under the project folder or installation directory. Current schema version is recorded with SQLite `PRAGMA user_version`.

## Future Windows integration boundary

The remaining Windows integration phases should add dedicated services for:

- Startup registration
- Global hotkey registration
- Native Windows notifications
- Reminder scheduling and snooze

Do not put these features into the task repository or directly into the dashboard view model. Keep platform-specific code isolated behind services.
