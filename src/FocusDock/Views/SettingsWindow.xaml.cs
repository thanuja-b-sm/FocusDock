using System.Windows;
using System.Windows.Input;
using FocusDock.ViewModels;

namespace FocusDock.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;

    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = _viewModel;
    }

    public void BringToFront()
    {
        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        _viewModel.RefreshExternalStates();
        Activate();
        Focus();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_viewModel.IsCapturingShortcut)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
            return;
        }

        e.Handled = true;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            _viewModel.CancelShortcutCapture();
            return;
        }

        _viewModel.ApplyCapturedShortcut(Keyboard.Modifiers, key);
    }

    private void CopyDbPath_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_viewModel.DatabasePath);
        }
        catch
        {
            // Ignore clipboard contention errors.
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
