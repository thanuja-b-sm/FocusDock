using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using FocusDock.Models;
using FocusDock.Services;

namespace FocusDock.Views;

public partial class TaskEditorWindow : Window
{
    private readonly TaskItem? _existingTask;
    private readonly TaskDefaultsSettings _taskDefaults;
    private readonly bool _isInitializing;

    public TaskItem? CreatedTask { get; private set; }

    public TaskEditorWindow(TaskItem? existingTask = null, TaskDefaultsSettings? taskDefaults = null)
    {
        _isInitializing = true;
        InitializeComponent();
        _existingTask = existingTask;
        _taskDefaults = taskDefaults ?? new TaskDefaultsSettings();
        _taskDefaults.Normalize();

        PriorityComboBox.SelectedIndex = (int)_taskDefaults.DefaultPriority;
        ReminderComboBox.ItemsSource = TaskInputHelper.GetReminderOptions(
            existingTask?.ReminderMinutesBefore ?? _taskDefaults.DefaultReminderMinutesBefore);
        SelectReminderOption(null);

        if (existingTask is null)
        {
            _isInitializing = false;
            return;
        }

        DialogHeading.Text = "Edit task";
        TitleTextBox.Text = existingTask.Title;
        DescriptionTextBox.Text = existingTask.Description;
        PriorityComboBox.SelectedIndex = (int)existingTask.Priority;

        if (existingTask.DueAtUtc.HasValue)
        {
            var localDue = existingTask.DueAtUtc.Value.ToLocalTime();
            DeadlineCheckBox.IsChecked = true;
            DueDatePicker.IsEnabled = true;
            DueTimeTextBox.IsEnabled = true;
            ReminderComboBox.IsEnabled = true;
            DueDatePicker.SelectedDate = localDue.Date;
            DueTimeTextBox.Text = localDue.ToString("hh:mm tt", CultureInfo.InvariantCulture);
            SelectReminderOption(existingTask.ReminderMinutesBefore);
        }

        _isInitializing = false;
    }

    private void DeadlineCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        var enabled = DeadlineCheckBox.IsChecked == true;
        DueDatePicker.IsEnabled = enabled;
        DueTimeTextBox.IsEnabled = enabled;
        ReminderComboBox.IsEnabled = enabled;

        if (enabled)
        {
            if (DueDatePicker.SelectedDate is null)
            {
                DueDatePicker.SelectedDate = DateTime.Today;
            }

            if (GetSelectedReminderMinutes() is null)
            {
                SelectReminderOption(_taskDefaults.DefaultReminderMinutesBefore);
            }
        }
        else
        {
            SelectReminderOption(null);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var title = TitleTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            MessageBox.Show(this, "Please enter a task title.", "Task title required",
                MessageBoxButton.OK, MessageBoxImage.Information);
            TitleTextBox.Focus();
            return;
        }

        if (title.Length > TaskService.MaxTitleLength)
        {
            MessageBox.Show(this, $"Task titles must be {TaskService.MaxTitleLength} characters or fewer.",
                "Task title too long",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        DateTimeOffset? dueAtUtc = null;
        int? reminderMinutesBefore = null;
        if (DeadlineCheckBox.IsChecked == true)
        {
            if (DueDatePicker.SelectedDate is not DateTime selectedDate)
            {
                MessageBox.Show(this, "Please choose a deadline date.", "Deadline date required",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!TaskInputHelper.TryParseLocalDeadline(
                    selectedDate,
                    DueTimeTextBox.Text,
                    allowEmptyTimeWhenDateSelected: false,
                    out dueAtUtc,
                    out var deadlineError))
            {
                MessageBox.Show(this, deadlineError ?? "Enter a valid time, for example 08:00 PM or 20:00.",
                    "Invalid deadline time",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                DueTimeTextBox.Focus();
                return;
            }

            reminderMinutesBefore = GetSelectedReminderMinutes();
        }

        var selectedPriority = (PriorityComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        if (!Enum.TryParse<TaskPriority>(selectedPriority, ignoreCase: true, out var priority))
        {
            priority = TaskPriority.Medium;
        }

        CreatedTask = new TaskItem
        {
            Id = _existingTask?.Id ?? Guid.NewGuid(),
            Title = title,
            Description = DescriptionTextBox.Text.Trim(),
            DueAtUtc = dueAtUtc,
            Priority = priority,
            IsCompleted = _existingTask?.IsCompleted ?? false,
            CreatedAtUtc = _existingTask?.CreatedAtUtc ?? DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow,
            CompletedAtUtc = _existingTask?.CompletedAtUtc,
            ReminderMinutesBefore = dueAtUtc.HasValue ? reminderMinutesBefore : null,
            SnoozedUntilUtc = _existingTask?.SnoozedUntilUtc,
            ReminderScheduleVersion = _existingTask?.ReminderScheduleVersion ?? 1
        };

        DialogResult = true;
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
