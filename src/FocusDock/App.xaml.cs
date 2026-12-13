using System.Windows;
using FocusDock.Data;
using FocusDock.Models;
using FocusDock.Services;
using FocusDock.ViewModels;
using FocusDock.Views;

namespace FocusDock;

public partial class App : Application
{
    private SingleInstanceService? _singleInstanceService;
    private GlobalHotkeyService? _globalHotkeyService;
    private SystemTrayService? _systemTrayService;
    private ReminderService? _reminderService;
    private SettingsService? _settingsService;
    private AppSettings? _settings;
    private StartupService? _startupService;
    private MainViewModel? _mainViewModel;
    private MainWindow? _mainWindow;
    private QuickAddWindow? _quickAddWindow;
    private bool _isExplicitExit;

    private async void Application_Startup(object sender, StartupEventArgs e)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var startHidden = e.Args.Any(arg =>
            string.Equals(arg, StartupService.StartHiddenArgument, StringComparison.OrdinalIgnoreCase));

        try
        {
            _singleInstanceService = new SingleInstanceService();
            if (!_singleInstanceService.TryAcquireOwnership())
            {
                await _singleInstanceService.SignalExistingInstanceAsync();
                _singleInstanceService.Dispose();
                _singleInstanceService = null;
                Shutdown(0);
                return;
            }

            _singleInstanceService.StartListening(() =>
            {
                Dispatcher.BeginInvoke(OpenDashboard);
            });

            _settingsService = new SettingsService();
            _settings = await _settingsService.LoadAsync();

            var database = new DatabaseService();
            await database.InitializeAsync();

            var reminderLogger = new ReminderDiagnosticLogger();
            var repository = new TaskRepository(database);
            var reminderRepository = new ReminderRepository(database);
            var taskService = new TaskService(repository, reminderLogger);
            _mainViewModel = new MainViewModel(taskService);
            await _mainViewModel.InitializeAsync();

            _reminderService = new ReminderService(reminderRepository, repository, reminderLogger);
            _startupService = new StartupService();
            _mainWindow = new MainWindow(_mainViewModel, _settingsService, _settings);

            _globalHotkeyService = new GlobalHotkeyService();
            var hotkeyRegistered = _globalHotkeyService.TryRegister(
                () => Dispatcher.BeginInvoke(OpenQuickAdd),
                out var hotkeyError);

            var canHideToTray = false;
            try
            {
                _systemTrayService = new SystemTrayService(
                    openDashboard: () => Dispatcher.BeginInvoke(OpenDashboard),
                    quickAddTask: () => Dispatcher.BeginInvoke(OpenQuickAdd),
                    showTodayTasks: () => Dispatcher.BeginInvoke(ShowTodayTasksFromTray),
                    exitApplication: () => Dispatcher.BeginInvoke(ExitApplication),
                    getStartWithWindowsState: () => _startupService.IsStartupEnabled(),
                    getShowDashboardOnStartupState: () => _settings.Startup.ShowDashboardOnStartup,
                    setStartWithWindows: SetStartWithWindows,
                    setShowDashboardOnStartup: SetShowDashboardOnStartup);
                _systemTrayService.Initialize();
                _systemTrayService.SetGlobalShortcutAvailability(hotkeyRegistered, hotkeyError);
                canHideToTray = true;

                if (!hotkeyRegistered && !string.IsNullOrWhiteSpace(hotkeyError))
                {
                    _systemTrayService.ShowWarningBalloon("FocusDock shortcut unavailable", hotkeyError);
                }
            }
            catch (Exception trayEx)
            {
                _systemTrayService?.Dispose();
                _systemTrayService = null;
                ShutdownMode = ShutdownMode.OnMainWindowClose;

                var extraHotkeyWarning = !hotkeyRegistered && !string.IsNullOrWhiteSpace(hotkeyError)
                    ? $"\n\n{hotkeyError}"
                    : string.Empty;

                MessageBox.Show(
                    $"FocusDock could not initialize the system tray icon.\n\nClosing the window will exit the application.\n\n{trayEx.Message}{extraHotkeyWarning}",
                    "FocusDock tray warning",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            _mainWindow.ConfigureTrayLifecycle(canHideToTray);
            MainWindow = _mainWindow;

            _reminderService.Start();

            if (!startHidden || !canHideToTray)
            {
                _mainWindow.Show();
            }
        }
        catch (Exception ex)
        {
            CleanupServices();
            MessageBox.Show(
                $"FocusDock could not start.\n\n{ex.Message}",
                "FocusDock startup error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        _isExplicitExit = true;
        CloseWindowsForExit();
        Shutdown(0);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        CleanupServices();
        base.OnExit(e);
    }

    private void OpenDashboard()
    {
        _mainWindow?.RestoreFromTray();
    }

    private void OpenQuickAdd()
    {
        if (_mainViewModel is null || _isExplicitExit)
        {
            return;
        }

        if (_quickAddWindow is not null)
        {
            _quickAddWindow.BringToFrontAndFocusTitle();
            return;
        }

        var window = new QuickAddWindow(task => _mainViewModel.AddTaskAsync(task));
        window.Closed += (_, _) => _quickAddWindow = null;
        _quickAddWindow = window;
        window.Show();
        window.BringToFrontAndFocusTitle();
    }

    private void ShowTodayTasksFromTray()
    {
        _mainViewModel?.SetFilterCommand.Execute("Today");
        _mainWindow?.RestoreFromTray();
    }

    private bool SetStartWithWindows(bool enabled)
    {
        if (_startupService is null || _settings is null)
        {
            return false;
        }

        var succeeded = enabled
            ? _startupService.TryEnableStartup(_settings.Startup.ShowDashboardOnStartup, out var errorMessage)
            : _startupService.TryDisableStartup(out errorMessage);

        if (!succeeded && !string.IsNullOrWhiteSpace(errorMessage))
        {
            MessageBox.Show(
                errorMessage,
                "FocusDock startup",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        return _startupService.IsStartupEnabled();
    }

    private bool SetShowDashboardOnStartup(bool showDashboard)
    {
        if (_settings is null || _settingsService is null || _startupService is null)
        {
            return showDashboard;
        }

        _settings.Startup.ShowDashboardOnStartup = showDashboard;
        _settingsService.Save(_settings);

        if (!_startupService.TrySyncRegistrationIfEnabled(showDashboard, out var errorMessage) &&
            !string.IsNullOrWhiteSpace(errorMessage))
        {
            MessageBox.Show(
                errorMessage,
                "FocusDock startup",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        return _settings.Startup.ShowDashboardOnStartup;
    }

    private void ExitApplication()
    {
        if (_isExplicitExit)
        {
            return;
        }
        _isExplicitExit = true;

        CloseWindowsForExit();
        Shutdown(0);
    }

    private void CloseWindowsForExit()
    {
        if (_quickAddWindow is not null)
        {
            _quickAddWindow.Close();
            _quickAddWindow = null;
        }

        if (_mainWindow is null)
        {
            return;
        }

        _mainWindow.PrepareForExplicitExit();
        if (_mainWindow.IsLoaded)
        {
            _mainWindow.Close();
        }
        else if (_settings is not null)
        {
            _settingsService?.Save(_settings);
        }
    }

    private void CleanupServices()
    {
        _reminderService?.Dispose();
        _reminderService = null;

        _globalHotkeyService?.Dispose();
        _globalHotkeyService = null;

        _systemTrayService?.Dispose();
        _systemTrayService = null;

        _singleInstanceService?.Dispose();
        _singleInstanceService = null;
    }
}
