using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using FocusDock.Models;
using FocusDock.Services;

namespace FocusDock.Views;

public partial class QuickAddWindow : Window
{
    private readonly Func<TaskItem, Task> _submitTaskAsync;
    private readonly TaskDefaultsSettings _taskDefaults;
    private bool _hasPositioned;
    private bool _hasDeadlineEnabled;
    private bool _isSubmitting;

    public QuickAddWindow(Func<TaskItem, Task> submitTaskAsync, TaskDefaultsSettings? taskDefaults = null)
    {
        InitializeComponent();
        _submitTaskAsync = submitTaskAsync ?? throw new ArgumentNullException(nameof(submitTaskAsync));
        _taskDefaults = taskDefaults ?? new TaskDefaultsSettings();
        _taskDefaults.Normalize();

        PriorityComboBox.SelectedIndex = (int)_taskDefaults.DefaultPriority;
        ReminderComboBox.ItemsSource = TaskInputHelper.GetReminderOptions(_taskDefaults.DefaultReminderMinutesBefore);
        SelectReminderOption(null);
        Loaded += QuickAddWindow_Loaded;
    }

    public void BringToFrontAndFocusTitle()
    {
        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Topmost = true;
        Activate();
        Focus();
        FocusTitleInput();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        PositionCenteredOnActiveMonitor();
    }

    private void QuickAddWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_hasPositioned)
        {
            _hasPositioned = true;
            PositionCenteredOnActiveMonitor();
        }

        FocusTitleInput();
    }

    private void PositionCenteredOnActiveMonitor()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var widthDip = ActualWidth > 0 ? ActualWidth : Width;
        var heightDip = ActualHeight > 0 ? ActualHeight : 470;
        var bounds = WindowPlacementHelper.ComputeCenteredOnActiveMonitorBounds(widthDip, heightDip);
        WindowPlacementHelper.ApplyPosition(hwnd, bounds.Left, bounds.Top);
    }

    private void FocusTitleInput()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            TitleTextBox.Focus();
            Keyboard.Focus(TitleTextBox);
            TitleTextBox.CaretIndex = TitleTextBox.Text.Length;
        });
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void DueDatePicker_SelectedDateChanged(object? sender, SelectionChangedEventArgs e)
    {
        var hasDate = DueDatePicker.SelectedDate.HasValue;
        if (hasDate)
        {
            if (string.IsNullOrWhiteSpace(DueTimeTextBox.Text))
            {
                DueTimeTextBox.Text = TaskInputHelper.DefaultDeadlineTimeText;
            }

            if (!_hasDeadlineEnabled)
            {
                _hasDeadlineEnabled = true;
                ReminderComboBox.IsEnabled = true;
                SelectReminderOption(_taskDefaults.DefaultReminderMinutesBefore);
            }
        }
        else
        {
            _hasDeadlineEnabled = false;
            ReminderComboBox.IsEnabled = false;
            SelectReminderOption(null);
        }

        UpdateClearDeadlineVisibility();
        HideError();
    }

    private void DueTimeTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateClearDeadlineVisibility();
        HideError();
    }

    private void Input_TextChanged(object sender, TextChangedEventArgs e) => HideError();

    private void ClearDeadline_Click(object sender, RoutedEventArgs e)
    {
        DueDatePicker.SelectedDate = null;
        DueTimeTextBox.Clear();
        _hasDeadlineEnabled = false;
        ReminderComboBox.IsEnabled = false;
        SelectReminderOption(null);
        UpdateClearDeadlineVisibility();
        HideError();
    }

    private void UpdateClearDeadlineVisibility()
    {
        var hasDeadlineInput = DueDatePicker.SelectedDate.HasValue || !string.IsNullOrWhiteSpace(DueTimeTextBox.Text);
        ClearDeadlineButton.Visibility = hasDeadlineInput ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (DueDatePicker.IsDropDownOpen || PriorityComboBox.IsDropDownOpen)
            {
                return;
            }

            e.Handled = true;
            Close();
            return;
        }

        if (e.Key != Key.Enter)
        {
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            await SubmitAsync();
            return;
        }

        var focusedElement = Keyboard.FocusedElement as DependencyObject;
        if (Keyboard.Modifiers == ModifierKeys.None &&
            !DueDatePicker.IsDropDownOpen &&
            !PriorityComboBox.IsDropDownOpen &&
            !IsDescendantOf(focusedElement, DueDatePicker) &&
            !Equals(focusedElement, DescriptionTextBox) &&
            !Equals(focusedElement, CancelButton) &&
            !Equals(focusedElement, ClearDeadlineButton) &&
            !Equals(focusedElement, HeaderCloseButton))
        {
            e.Handled = true;
            await SubmitAsync();
        }
    }

    private static bool IsDescendantOf(DependencyObject? node, DependencyObject ancestor)
    {
        while (node is not null)
        {
            if (ReferenceEquals(node, ancestor))
            {
                return true;
            }
            node = VisualTreeHelper.GetParent(node);
        }

        return false;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private async void Save_Click(object sender, RoutedEventArgs e) => await SubmitAsync();

    private async Task SubmitAsync()
    {
        if (_isSubmitting)
        {
            return;
        }

        var selectedPriority = (PriorityComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        if (!Enum.TryParse<TaskPriority>(selectedPriority, ignoreCase: true, out var priority))
        {
            priority = TaskPriority.Medium;
        }

        var reminderMinutes = DueDatePicker.SelectedDate.HasValue
            ? GetSelectedReminderMinutes()
            : null;

        if (!TaskInputHelper.TryCreateTask(
                TitleTextBox.Text,
                DescriptionTextBox.Text,
                DueDatePicker.SelectedDate,
                DueTimeTextBox.Text,
                allowEmptyTimeWhenDateSelected: true,
                priority,
                reminderMinutes,
                out var task,
                out var errorMessage) ||
            task is null)
        {
            ShowError(errorMessage ?? "Please check the task details and try again.");
            if (errorMessage is not null && errorMessage.Contains("time", StringComparison.OrdinalIgnoreCase))
            {
                DueTimeTextBox.Focus();
            }
            else
            {
                TitleTextBox.Focus();
            }
            return;
        }

        _isSubmitting = true;
        SaveButton.IsEnabled = false;
        HideError();

        try
        {
            await _submitTaskAsync(task);
            Close();
        }
        catch (Exception ex)
        {
            _isSubmitting = false;
            SaveButton.IsEnabled = true;
            ShowError(ex.Message);
        }
    }

    private void ShowError(string message)
    {
        ErrorTextBlock.Text = message;
        ErrorBanner.Visibility = Visibility.Visible;
    }

    private void HideError()
    {
        if (ErrorBanner.Visibility == Visibility.Visible)
        {
            ErrorBanner.Visibility = Visibility.Collapsed;
            ErrorTextBlock.Text = string.Empty;
        }
    }

    private int? GetSelectedReminderMinutes() =>
        (ReminderComboBox.SelectedItem as ReminderOption)?.MinutesBefore;

    private void SelectReminderOption(int? minutesBefore)
    {
        if (ReminderComboBox.ItemsSource is not IEnumerable<ReminderOption> options)
        {
            return;
        }

        ReminderComboBox.SelectedItem = options.FirstOrDefault(option => option.MinutesBefore == minutesBefore)
                                        ?? options.FirstOrDefault(option => option.MinutesBefore is null);
    }
}
