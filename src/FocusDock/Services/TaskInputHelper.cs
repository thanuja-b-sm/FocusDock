using System.Globalization;
using FocusDock.Models;

namespace FocusDock.Services;

public static class TaskInputHelper
{
    public const string DefaultDeadlineTimeText = "08:00 PM";

    private static readonly string[] AcceptedTimeFormats = ["h:mm tt", "hh:mm tt", "H:mm", "HH:mm"];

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
            Priority = priority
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
