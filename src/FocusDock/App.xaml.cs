using System.Windows;
using FocusDock.Data;
using FocusDock.Services;
using FocusDock.ViewModels;
using FocusDock.Views;

namespace FocusDock;

public partial class App : Application
{
    private async void Application_Startup(object sender, StartupEventArgs e)
    {
        try
        {
            var settingsService = new SettingsService();
            var settings = await settingsService.LoadAsync();

            var database = new DatabaseService();
            await database.InitializeAsync();

            var repository = new TaskRepository(database);
            var taskService = new TaskService(repository);
            var viewModel = new MainViewModel(taskService);

            var mainWindow = new MainWindow(viewModel, settingsService, settings);
            MainWindow = mainWindow;
            mainWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"FocusDock could not start.\n\n{ex.Message}",
                "FocusDock startup error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }
}
