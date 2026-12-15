using System.Windows;
using FocusDock.Data;
using FocusDock.Models;
using FocusDock.Services;
using FocusDock.ViewModels;
using FocusDock.Views;

namespace FocusDock;

public partial class App : Application
{
    private RuntimeBootstrapHelper? _runtimeBootstrap;
    private SingleInstanceService? _singleInstanceService;
    private GlobalHotkeyService? _globalHotkeyService;
    private SystemTrayService? _systemTrayService;
    private ReminderService? _reminderService;
    private NotificationService? _notificationService;
    private SettingsService? _settingsService;
    private AppSettings? _settings;
    private StartupService? _startupService;
    private MainViewModel? _mainViewModel;
    private MainWindow? _mainWindow;
    private QuickAddWindow? _quickAddWindow;
    private SettingsWindow? _settingsWindow;
    private HelpWindow? _helpWindow;
    private string _databasePath = string.Empty;
    private bool _isExplicitExit;

    private async void Application_Startup(object sender, StartupEventArgs e)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var startHidden = e.Args.Any(arg =>
            string.Equals(arg, StartupService.StartHiddenArgument, StringComparison.OrdinalIgnoreCase));

        try
        {
            _runtimeBootstrap = new RuntimeBootstrapHelper();
            var runtimeReady = _runtimeBootstrap.TryInitialize();

            var coldActivation = runtimeReady ? NotificationService.TryGetColdStartActivation() : null;

            _singleInstanceService = new SingleInstanceService();
            if (!_singleInstanceService.TryAcquireOwnership())
            {
                await _singleInstanceService.SignalExistingInstanceAsync(coldActivation);
                CleanupServices();
                Shutdown(0);
                return;
            }

            _settingsService = new SettingsService();
            _settings = await _settingsService.LoadAsync();
            if (!string.IsNullOrWhiteSpace(_settingsService.LoadError))
            {
                MessageBox.Show(
                    _settingsService.LoadError,
                    "FocusDock settings could not be loaded",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            ThemeService.ApplyTheme(_settings.Appearance.Theme);

            var reminderLogger = new ReminderDiagnosticLogger();
            if (!runtimeReady && !string.IsNullOrWhiteSpace(_runtimeBootstrap.ErrorMessage))
            {
                reminderLogger.Log("RuntimeBootstrap", _runtimeBootstrap.ErrorMessage);
            }

            var database = new DatabaseService();
            _databasePath = database.DatabasePath;
            await database.InitializeAsync();

            var taskRepository = new TaskRepository(database);
            var reminderRepository = new ReminderRepository(database);
            var taskService = new TaskService(taskRepository, reminderLogger);
            _reminderService = new ReminderService(reminderRepository, taskRepository, reminderLogger);

            _notificationService = new NotificationService(
                _reminderService,
                taskService,
                reminderLogger,
                Dispatcher,
                preferences: _settings.Notifications,
                onTaskUpdatedInUi: updatedTask => Dispatcher.BeginInvoke(() => _mainViewModel?.SyncExternalTaskUpdate(updatedTask)),
                onOpenTaskInUi: task => Dispatcher.BeginInvoke(() => OpenTaskFromNotification(task)),
                onNotificationsDisabledWarning: message => Dispatcher.BeginInvoke(() => _systemTrayService?.ShowWarningBalloon("FocusDock notifications disabled", message)));

            var notificationsRegistered = runtimeReady && _notificationService.TryRegister();

            var activationPayload = (runtimeReady ? NotificationService.TryGetColdStartActivation() : null)
                ?? coldActivation;

            if (activationPayload is not null && NotificationService.IsBackgroundOnlyAction(activationPayload))
            {
                await _notificationService.HandleActivationAsync(activationPayload);
                await _notificationService.StopAsync();
                CleanupServices();
                Shutdown(0);
                return;
            }

            _singleInstanceService.StartListening(
                onActivateRequested: () => Dispatcher.BeginInvoke(OpenDashboard),
                onNotificationActivated: payload => Dispatcher.BeginInvoke(() => _ = _notificationService?.HandleActivationAsync(payload)));

            _mainViewModel = new MainViewModel(taskService);
            await _mainViewModel.InitializeAsync();

            _startupService = new StartupService();
            _startupService.ReconcileExistingRegistration(_settings.Startup.ShowDashboardOnStartup);
            _mainWindow = new MainWindow(_mainViewModel, _settingsService, _settings, NotifySettingsSaveFailure);

            _globalHotkeyService = new GlobalHotkeyService();
            var hotkeyRegistered = _globalHotkeyService.TryRegister(
                () => Dispatcher.BeginInvoke(OpenQuickAdd),
                _settings.Shortcut.Modifiers,
                _settings.Shortcut.VirtualKey,
                _settings.Shortcut.DisplayText,
                out var hotkeyError);

            var canHideToTray = false;
            try
            {
                _systemTrayService = new SystemTrayService(
                    openDashboard: () => Dispatcher.BeginInvoke(OpenDashboard),
                    quickAddTask: () => Dispatcher.BeginInvoke(OpenQuickAdd),
                    showTodayTasks: () => Dispatcher.BeginInvoke(ShowTodayTasksFromTray),
                    openSettings: () => Dispatcher.BeginInvoke(OpenSettings),
                    openHelp: () => Dispatcher.BeginInvoke(OpenHelp),
                    exitApplication: () => Dispatcher.BeginInvoke(() => _ = ExitApplicationAsync()),
                    getStartWithWindowsState: () => _startupService.IsStartupEnabled(),
                    getShowDashboardOnStartupState: () => _settings.Startup.ShowDashboardOnStartup,
                    setStartWithWindows: SetStartWithWindows,
                    setShowDashboardOnStartup: SetShowDashboardOnStartup);
                _systemTrayService.Initialize();
                _systemTrayService.SetGlobalShortcutAvailability(
                    hotkeyRegistered,
                    _settings.Shortcut.DisplayText,
                    hotkeyError);
                canHideToTray = true;

                if (!hotkeyRegistered && !string.IsNullOrWhiteSpace(hotkeyError))
                {
                    _systemTrayService.ShowWarningBalloon("FocusDock shortcut unavailable", hotkeyError);
                }
                else if (!runtimeReady && !string.IsNullOrWhiteSpace(_runtimeBootstrap.ErrorMessage))
                {
                    _systemTrayService.ShowWarningBalloon(
                        "FocusDock notifications unavailable",
                        "Windows App Runtime 2.7 is required for native notifications.");
                }
                else if (!notificationsRegistered)
                {
                    _systemTrayService.ShowWarningBalloon(
                        "FocusDock notifications unavailable",
                        "Could not register Windows notifications. Reminders will remain queued.");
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

            _mainWindow.ConfigureLifecycleCallbacks(
                canHideToTray,
                openSettingsAction: OpenSettings,
                openHelpAction: OpenHelp,
                requestExitAction: () => _ = ExitApplicationAsync());
            MainWindow = _mainWindow;

            // Subscribe NotificationService before ReminderService starts its immediate scan.
            if (notificationsRegistered)
            {
                _notificationService.StartProcessing();
            }

            if (_settings.Notifications.RemindersEnabled)
            {
                _reminderService.Start();
            }

            if (activationPayload is not null)
            {
                await _notificationService.HandleActivationAsync(activationPayload);
            }
            else if (!startHidden || !canHideToTray)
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
        CleanupServices();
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

    private void OpenSettings()
    {
        if (_isExplicitExit || _settings is null || _settingsService is null ||
            _startupService is null || _globalHotkeyService is null || _mainWindow is null)
        {
            return;
        }

        if (_settingsWindow is not null)
        {
            _settingsWindow.BringToFront();
            return;
        }

        var viewModel = new SettingsViewModel(
            _settings,
            _settingsService,
            _startupService,
            _globalHotkeyService,
            _databasePath,
            applyWindowPreferences: () => _mainWindow.ApplyWindowPreferences(),
            resetWindowPosition: () => _mainWindow.ResetToDefaultPosition(),
            applyRemindersEnabledAsync: ApplyRemindersEnabledAsync,
            notifyNotificationPreferencesUpdated: () => _notificationService?.NotifyPreferencesUpdated(),
            updateTrayShortcutState: (available, display, reason) =>
                _systemTrayService?.SetGlobalShortcutAvailability(available, display, reason));

        var window = new SettingsWindow(viewModel);
        window.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow = window;
        window.Show();
        window.BringToFront();
    }

    private void OpenHelp()
    {
        if (_isExplicitExit)
        {
            return;
        }

        if (_helpWindow is not null)
        {
            _helpWindow.BringToFront();
            return;
        }

        var window = new HelpWindow(() => _globalHotkeyService?.ActiveShortcutDisplay ?? GlobalHotkeyService.DefaultShortcutDisplay);
        window.Closed += (_, _) => _helpWindow = null;
        _helpWindow = window;
        window.Show();
        window.BringToFront();
    }

    private async Task ApplyRemindersEnabledAsync(bool enabled)
    {
        if (_reminderService is null)
        {
            return;
        }

        if (enabled)
        {
            _reminderService.Start();
        }
        else
        {
            await _reminderService.StopAsync();
        }
    }

    private void OpenTaskFromNotification(TaskItem? task)
    {
        if (_mainViewModel is not null && task is not null)
        {
            _mainViewModel.SyncExternalTaskUpdate(task);
            _mainViewModel.SetFilterCommand.Execute(task.IsCompleted ? "Completed" : "All Open");
        }

        _mainWindow?.RestoreFromTray();

        if (task is not null)
        {
            _mainWindow?.BringTaskIntoView(task.Id);
        }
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

        var window = new QuickAddWindow(
            task => _mainViewModel.AddTaskAsync(task),
            _settings?.TaskDefaults);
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

        if (_settingsWindow is { DataContext: SettingsViewModel vm })
        {
            vm.RefreshExternalStates();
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
        SaveSettings();

        if (!_startupService.TrySyncRegistrationIfEnabled(showDashboard, out var errorMessage) &&
            !string.IsNullOrWhiteSpace(errorMessage))
        {
            MessageBox.Show(
                errorMessage,
                "FocusDock startup",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        if (_settingsWindow is { DataContext: SettingsViewModel vm })
        {
            vm.RefreshExternalStates();
        }

        return _settings.Startup.ShowDashboardOnStartup;
    }

    private async Task ExitApplicationAsync()
    {
        if (_isExplicitExit)
        {
            return;
        }
        _isExplicitExit = true;

        CloseWindowsForExit();

        if (_notificationService is not null)
        {
            await _notificationService.StopAsync();
        }

        if (_reminderService is not null)
        {
            await _reminderService.StopAsync();
        }

        CleanupServices();
        Shutdown(0);
    }

    private void CloseWindowsForExit()
    {
        if (_helpWindow is not null)
        {
            _helpWindow.Close();
            _helpWindow = null;
        }

        if (_settingsWindow is not null)
        {
            _settingsWindow.Close();
            _settingsWindow = null;
        }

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
            SaveSettings();
        }
    }

    private void SaveSettings()
    {
        if (_settingsService is null || _settings is null)
        {
            return;
        }

        var error = _settingsService.Save(_settings);
        if (!string.IsNullOrWhiteSpace(error))
        {
            NotifySettingsSaveFailure(error);
        }
    }

    private void NotifySettingsSaveFailure(string message)
    {
        void ShowWarning()
        {
            MessageBox.Show(message, "Settings could not be saved",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        if (Dispatcher.CheckAccess())
        {
            ShowWarning();
        }
        else
        {
            Dispatcher.BeginInvoke(ShowWarning);
        }
    }

    private void CleanupServices()
    {
        _notificationService?.Dispose();
        _notificationService = null;

        _reminderService?.Dispose();
        _reminderService = null;

        _globalHotkeyService?.Dispose();
        _globalHotkeyService = null;

        _systemTrayService?.Dispose();
        _systemTrayService = null;

        _singleInstanceService?.Dispose();
        _singleInstanceService = null;

        _runtimeBootstrap?.Dispose();
        _runtimeBootstrap = null;
    }
}
