using FocusDock.Data;
using FocusDock.Models;

namespace FocusDock.Services;

public sealed class TaskService
{
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 2000;

    private readonly TaskRepository _repository;
    private readonly ReminderDiagnosticLogger? _reminderLogger;

    public TaskService(TaskRepository repository, ReminderDiagnosticLogger? reminderLogger = null)
    {
        _repository = repository;
        _reminderLogger = reminderLogger;
    }

    public Task<IReadOnlyList<TaskItem>> GetAllAsync(CancellationToken cancellationToken = default) =>
        _repository.GetAllAsync(cancellationToken);

    public Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _repository.GetByIdAsync(id, cancellationToken);

    public async Task<TaskItem> AddAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        NormalizeAndValidate(task);
        if (task.Id == Guid.Empty)
        {
            task.Id = Guid.NewGuid();
        }

        if (task.ReminderScheduleVersion < 1)
        {
            task.ReminderScheduleVersion = 1;
        }

        var now = DateTimeOffset.UtcNow;
        if (task.CreatedAtUtc == default)
        {
            task.CreatedAtUtc = now;
        }
        task.UpdatedAtUtc = now;

        await _repository.InsertAsync(task, cancellationToken);
        return task;
    }

    public async Task UpdateAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        NormalizeAndValidate(task);
        task.UpdatedAtUtc = DateTimeOffset.UtcNow;
        var cancelledCount = await _repository.UpdateAsync(task, cancellationToken);
        if (cancelledCount > 0)
        {
            _reminderLogger?.Log(
                "Cancelled",
                $"Task={task.Id:D} CancelledEvents={cancelledCount} Reason=TaskUpdated");
        }
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var cancelledCount = await _repository.DeleteAsync(id, cancellationToken);
        if (cancelledCount > 0)
        {
            _reminderLogger?.Log(
                "Cancelled",
                $"Task={id:D} CancelledEvents={cancelledCount} Reason=TaskDeleted");
        }
    }

    public static void NormalizeAndValidate(TaskItem task)
    {
        task.Title = task.Title.Trim();
        task.Description = task.Description?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(task.Title))
        {
            throw new InvalidOperationException("A task title is required.");
        }

        if (task.Title.Length > MaxTitleLength)
        {
            throw new InvalidOperationException($"Task titles must be {MaxTitleLength} characters or fewer.");
        }

        if (task.Description.Length > MaxDescriptionLength)
        {
            throw new InvalidOperationException("Descriptions must be 2,000 characters or fewer.");
        }

        if (!Enum.IsDefined(task.Priority))
        {
            task.Priority = TaskPriority.Medium;
        }

        if (task.DueAtUtc.HasValue)
        {
            task.DueAtUtc = task.DueAtUtc.Value.ToUniversalTime();
            if (task.ReminderMinutesBefore.HasValue && task.ReminderMinutesBefore.Value < 0)
            {
                throw new InvalidOperationException("Reminder lead time cannot be negative.");
            }
        }
        else
        {
            task.ReminderMinutesBefore = null;
            task.SnoozedUntilUtc = null;
        }

        if (task.SnoozedUntilUtc.HasValue)
        {
            task.SnoozedUntilUtc = task.SnoozedUntilUtc.Value.ToUniversalTime();
        }
    }
}
