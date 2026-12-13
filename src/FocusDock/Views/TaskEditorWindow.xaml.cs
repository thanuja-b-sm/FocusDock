using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using FocusDock.Models;

namespace FocusDock.Views;

public partial class TaskEditorWindow : Window
{
    private readonly TaskItem? _existingTask;

    public TaskItem? CreatedTask { get; private set; }

    public TaskEditorWindow(TaskItem? existingTask = null)
    {
        InitializeComponent();
        _existingTask = existingTask;

        if (existingTask is null)
        {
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
            DueDatePicker.SelectedDate = localDue.Date;
            DueTimeTextBox.Text = localDue.ToString("hh:mm tt", CultureInfo.InvariantCulture);
        }
    }

    private void DeadlineCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        var enabled = DeadlineCheckBox.IsChecked == true;
        DueDatePicker.IsEnabled = enabled;
        DueTimeTextBox.IsEnabled = enabled;
        if (enabled && DueDatePicker.SelectedDate is null)
        {
            DueDatePicker.SelectedDate = DateTime.Today;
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

        if (title.Length > 200)
        {
            MessageBox.Show(this, "Task titles must be 200 characters or fewer.", "Task title too long",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        DateTimeOffset? dueAtUtc = null;
        if (DeadlineCheckBox.IsChecked == true)
        {
            if (DueDatePicker.SelectedDate is not DateTime selectedDate)
            {
                MessageBox.Show(this, "Please choose a deadline date.", "Deadline date required",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var acceptedFormats = new[] { "h:mm tt", "hh:mm tt", "H:mm", "HH:mm" };
            if (!DateTime.TryParseExact(DueTimeTextBox.Text.Trim(), acceptedFormats,
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedTime))
            {
                MessageBox.Show(this, "Enter a valid time, for example 08:00 PM or 20:00.", "Invalid deadline time",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                DueTimeTextBox.Focus();
                return;
            }

            var localDateTime = DateTime.SpecifyKind(
                selectedDate.Date.Add(parsedTime.TimeOfDay), DateTimeKind.Local);
            dueAtUtc = new DateTimeOffset(localDateTime).ToUniversalTime();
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
            CompletedAtUtc = _existingTask?.CompletedAtUtc
        };

        DialogResult = true;
    }

}
