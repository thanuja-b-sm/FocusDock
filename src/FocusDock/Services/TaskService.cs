using FocusDock.Data;
using FocusDock.Models;

namespace FocusDock.Services;

public sealed class TaskService
{
    private readonly TaskRepository _repository;

    public TaskService(TaskRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<TaskItem>> GetAllAsync(CancellationToken cancellationToken = default) =>
        _repository.GetAllAsync(cancellationToken);

    public async Task<TaskItem> AddAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        NormalizeAndValidate(task);
        if (task.Id == Guid.Empty)
        {
            task.Id = Guid.NewGuid();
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
        await _repository.UpdateAsync(task, cancellationToken);
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        _repository.DeleteAsync(id, cancellationToken);

    private static void NormalizeAndValidate(TaskItem task)
    {
        task.Title = task.Title.Trim();
        task.Description = task.Description?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(task.Title))
        {
            throw new InvalidOperationException("A task title is required.");
        }

        if (task.Title.Length > 200)
        {
            throw new InvalidOperationException("Task titles must be 200 characters or fewer.");
        }

        if (task.Description.Length > 2000)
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
        }
    }
}
