# FocusDock architecture

## Runtime flow

1. `App.xaml.cs` starts the WPF application.
2. `DatabaseService` creates the LocalAppData folder and initializes the SQLite schema.
3. `TaskRepository` performs parameterized SQLite operations.
4. `TaskService` applies basic task validation and delegates persistence.
5. `MainViewModel` loads tasks, applies the selected view filter, and exposes commands to the dashboard.
6. `MainWindow` displays the view model and handles WPF-specific window/dialog interactions.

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

The future Windows integration phase should add dedicated services for:

- Startup registration
- System tray lifecycle
- Global hotkey registration
- Native Windows notifications
- Reminder scheduling and snooze

Do not put these features into the task repository or directly into the dashboard view model. Keep platform-specific code isolated behind services.
