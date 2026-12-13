namespace FocusDock.Models;

public enum ReminderEventType
{
    UpcomingDeadline = 0,
    DeadlineReached = 1,
    SnoozedReminder = 2
}

public enum ReminderEventStatus
{
    Pending = 0,
    Delivered = 1,
    Cancelled = 2
}

public sealed class ReminderEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TaskId { get; set; }
    public ReminderEventType EventType { get; set; }
    public DateTimeOffset ScheduledAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public ReminderEventStatus Status { get; set; } = ReminderEventStatus.Pending;
    public string DeduplicationKey { get; set; } = string.Empty;
}
