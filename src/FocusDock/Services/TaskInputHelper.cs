using System.Globalization;
using FocusDock.Models;

namespace FocusDock.Services;

public sealed record ReminderOption(string Label, int? MinutesBefore)
{
    public override string ToString() => Label;
}

public static class TaskInputHelper
{
    public const string DefaultDeadlineTimeText = "08:00 PM";
    public const int DefaultReminderMinutes = 30;

    private static readonly string[] AcceptedTimeFormats = ["h:mm tt", "hh:mm tt", "H:mm", "HH:mm"];

    private static readonly ReminderOption[] StandardReminderOptions =
    [
        new("No reminder", null),
        new("At deadline", 0),
        new("5 minutes before", 5),
        new("10 minutes before", 10),
        new("15 minutes before", 15),
        new("30 minutes before", 30),
        new("60 minutes before", 60)
    ];

    public static IReadOnlyList<ReminderOption> GetReminderOptions(int? currentValue = null)
    {
        if (!currentValue.HasValue || StandardReminderOptions.Any(option => option.MinutesBefore == currentValue.Value))
        {
            return StandardReminderOptions;
        }

        var options = new List<ReminderOption>(StandardReminderOptions)
        {
            new($"{currentValue.Value} minutes before", currentValue.Value)
        };
        return options;
    }

    public static bool TryParseLocalDeadline(
        DateTime? selectedDate,
        string? timeText,
        bool allowEmptyTimeWhenDateSelected,
        out DateTimeOffset? dueAtUtc,
        out string? errorMessage)
    {
        var trimmedTime = (timeText ?? string.Empty).Trim();

        if (!selectedDate.HasValue)
        {
            dueAtUtc = null;
            if (!string.IsNullOrEmpty(trimmedTime))
            {
                errorMessage = TryParseTime(trimmedTime, out _)
                    ? "Please choose a deadline date or clear the time."
                    : "Enter a valid time (for example 08:00 PM or 20:00) and choose a deadline date.";
                return false;
            }

            errorMessage = null;
            return true;
        }

        var effectiveTime = string.IsNullOrEmpty(trimmedTime) && allowEmptyTimeWhenDateSelected
            ? DefaultDeadlineTimeText
            : trimmedTime;

        if (!TryParseTime(effectiveTime, out var parsedTime))
        {
            dueAtUtc = null;
            errorMessage = "Enter a valid time, for example 08:00 PM or 20:00.";
            return false;
        }

        var localDateTime = DateTime.SpecifyKind(
            selectedDate.Value.Date.Add(parsedTime.TimeOfDay),
            DateTimeKind.Local);

        if (TimeZoneInfo.Local.IsInvalidTime(localDateTime))
        {
            dueAtUtc = null;
            errorMessage = "That local time does not exist because the clocks move forward. Choose a different time.";
            return false;
        }

        dueAtUtc = new DateTimeOffset(localDateTime).ToUniversalTime();
        errorMessage = null;
        return true;
    }

    public static bool TryCreateTask(
        string? title,
        string? description,
        DateTime? selectedDate,
        string? timeText,
        bool allowEmptyTimeWhenDateSelected,
        TaskPriority priority,
        int? reminderMinutesBefore,
        out TaskItem? task,
        out string? errorMessage)
    {
        if (!TryParseLocalDeadline(
                selectedDate,
                timeText,
                allowEmptyTimeWhenDateSelected,
                out var dueAtUtc,
                out errorMessage))
        {
            task = null;
            return false;
        }

        var candidate = new TaskItem
        {
            Title = title ?? string.Empty,
            Description = description ?? string.Empty,
            DueAtUtc = dueAtUtc,
            Priority = priority,
            ReminderMinutesBefore = dueAtUtc.HasValue ? reminderMinutesBefore : null
        };

        try
        {
            TaskService.NormalizeAndValidate(candidate);
            task = candidate;
            errorMessage = null;
            return true;
        }
        catch (InvalidOperationException ex)
        {
            task = null;
            errorMessage = ex.Message;
            return false;
        }
    }

    private static bool TryParseTime(string input, out DateTime parsedTime) =>
        DateTime.TryParseExact(
            input,
            AcceptedTimeFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out parsedTime);
}
