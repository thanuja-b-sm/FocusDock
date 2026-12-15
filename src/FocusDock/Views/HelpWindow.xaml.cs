using System.Windows;
using System.Windows.Input;

namespace FocusDock.Views;

public partial class HelpWindow : Window
{
    private readonly Func<string> _getShortcutDisplay;

    public HelpWindow(Func<string> getShortcutDisplay)
    {
        InitializeComponent();
        _getShortcutDisplay = getShortcutDisplay ?? throw new ArgumentNullException(nameof(getShortcutDisplay));
        UpdateShortcutText();
    }

    public void BringToFront()
    {
        UpdateShortcutText();

        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Focus();
    }

    private void UpdateShortcutText()
    {
        var shortcut = _getShortcutDisplay();
        if (!string.IsNullOrWhiteSpace(shortcut))
        {
            ShortcutRun.Text = shortcut;
        }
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
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
