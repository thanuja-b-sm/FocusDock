using System.Windows;
using FocusDock.Data;
using FocusDock.Services;
using FocusDock.ViewModels;
using FocusDock.Views;

namespace FocusDock;

public partial class App : Application
{
    private SingleInstanceService? _singleInstanceService;
    private SystemTrayService? _systemTrayService;
    private MainViewModel? _mainViewModel;
    private MainWindow? _mainWindow;
    private bool _isExplicitExit;

    private async void Application_Startup(object sender, StartupEventArgs e)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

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

            var settingsService = new SettingsService();
            var settings = await settingsService.LoadAsync();

            var database = new DatabaseService();
            await database.InitializeAsync();

            var repository = new TaskRepository(database);
            var taskService = new TaskService(repository);
            _mainViewModel = new MainViewModel(taskService);
            _mainWindow = new MainWindow(_mainViewModel, settingsService, settings);

            var canHideToTray = false;
            try
            {
                _systemTrayService = new SystemTrayService(
                    openDashboard: () => Dispatcher.BeginInvoke(OpenDashboard),
                    quickAddTask: () => Dispatcher.BeginInvoke(QuickAddFromTray),
                    showTodayTasks: () => Dispatcher.BeginInvoke(ShowTodayTasksFromTray),
                    exitApplication: () => Dispatcher.BeginInvoke(ExitApplication));
                _systemTrayService.Initialize();
                canHideToTray = true;
            }
            catch (Exception trayEx)
            {
                _systemTrayService?.Dispose();
                _systemTrayService = null;
                ShutdownMode = ShutdownMode.OnMainWindowClose;

                MessageBox.Show(
                    $"FocusDock could not initialize the system tray icon.\n\nClosing the window will exit the application.\n\n{trayEx.Message}",
                    "FocusDock tray warning",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            _mainWindow.ConfigureTrayLifecycle(canHideToTray);
            MainWindow = _mainWindow;
            _mainWindow.Show();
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
        _mainWindow?.PrepareForExplicitExit();
        _mainWindow?.Close();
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

    private void QuickAddFromTray()
    {
        _mainWindow?.RestoreForQuickAdd();
    }

    private void ShowTodayTasksFromTray()
    {
        _mainViewModel?.SetFilterCommand.Execute("Today");
        _mainWindow?.RestoreFromTray();
    }

    private void ExitApplication()
    {
        if (_isExplicitExit)
        {
            return;
        }
        _isExplicitExit = true;

        _mainWindow?.PrepareForExplicitExit();
        _mainWindow?.Close();
        Shutdown(0);
    }

    private void CleanupServices()
    {
        _systemTrayService?.Dispose();
        _systemTrayService = null;

        _singleInstanceService?.Dispose();
        _singleInstanceService = null;
    }
}
