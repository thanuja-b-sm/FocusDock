using FocusDock.Models;

namespace FocusDock.ViewModels;

public sealed class TaskCardViewModel
{
    public TaskItem Item { get; }
    public string Title => Item.Title;
    public TaskPriority Priority => Item.Priority;
    public string PriorityLabel => Item.Priority.ToString();
    public bool IsCompleted => Item.IsCompleted;
    public string CompletionGlyph => Item.IsCompleted ? "✓" : "○";
    public bool IsOverdue => Item.DueAtUtc.HasValue && Item.DueAtUtc.Value < DateTimeOffset.Now && !Item.IsCompleted;
    public bool HasReminder => !Item.IsCompleted && Item.DueAtUtc.HasValue && Item.ReminderMinutesBefore.HasValue;

    public string ReminderBadgeLabel => Item.ReminderMinutesBefore switch
    {
        0 => "At due",
        > 0 => $"{Item.ReminderMinutesBefore.Value}m",
        _ => string.Empty
    };

    public string DueLabel
    {
        get
        {
            if (!Item.DueAtUtc.HasValue)
            {
                return "No deadline";
            }

            var localDue = Item.DueAtUtc.Value.ToLocalTime();
            var now = DateTime.Now;
            var time = localDue.ToString("h:mm tt");

            if (IsOverdue)
            {
                return localDue.Date == now.Date
                    ? $"Overdue · Today, {time}"
                    : $"Overdue · {localDue:MMM d}, {time}";
            }

            if (localDue.Date == now.Date)
            {
                return $"Today · {time}";
            }

            if (localDue.Date == now.Date.AddDays(1))
            {
                return $"Tomorrow · {time}";
            }

            return localDue.ToString("ddd, MMM d · h:mm tt");
        }
    }

    public TaskCardViewModel(TaskItem item)
    {
        Item = item;
    }
}
