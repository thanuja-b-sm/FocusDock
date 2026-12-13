using System.Windows;
using System.Windows.Input;
using FocusDock.Models;
using FocusDock.ViewModels;

namespace FocusDock.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _hasInitialized;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.ErrorOccurred += HandleViewModelError;
        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_hasInitialized)
        {
            return;
        }
        _hasInitialized = true;
        PositionOnRightSide();

        try
        {
            await _viewModel.InitializeAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not load tasks",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void PositionOnRightSide()
    {
        var workArea = SystemParameters.WorkArea;
        Height = Math.Min(820, Math.Max(620, workArea.Height - 32));
        Left = Math.Max(workArea.Left + 8, workArea.Right - Width - 22);
        Top = workArea.Top + Math.Max(12, (workArea.Height - Height) / 2);
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private async void NewTask_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new TaskEditorWindow { Owner = this };
        if (dialog.ShowDialog() == true && dialog.CreatedTask is not null)
        {
            try
            {
                await _viewModel.AddTaskAsync(dialog.CreatedTask);
            }
            catch (Exception ex)
            {
                HandleViewModelError(ex.Message);
            }
        }
    }

    private async void EditTask_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not TaskCardViewModel card)
        {
            return;
        }

        var dialog = new TaskEditorWindow(card.Item) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.CreatedTask is not null)
        {
            try
            {
                await _viewModel.UpdateTaskAsync(dialog.CreatedTask);
            }
            catch (Exception ex)
            {
                HandleViewModelError(ex.Message);
            }
        }
    }

    private void QuickTaskTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel.AddQuickTaskCommand.CanExecute(null))
        {
            _viewModel.AddQuickTaskCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void HandleViewModelError(string message)
    {
        MessageBox.Show(this, message, "FocusDock", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
