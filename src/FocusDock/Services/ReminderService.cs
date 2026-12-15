using System.Globalization;
using FocusDock.Data;
using FocusDock.Models;
using Microsoft.Win32;

namespace FocusDock.Services;

public sealed class ReminderService : IAsyncDisposable, IDisposable
{
    public static readonly TimeSpan DefaultScanInterval = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan Snooze10Minutes = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan Snooze30Minutes = TimeSpan.FromMinutes(30);
    public static readonly IReadOnlyList<TimeSpan> SupportedSnoozeDurations =
    [
        Snooze10Minutes,
        Snooze30Minutes
    ];

    private readonly ReminderRepository _reminderRepository;
    private readonly TaskRepository _taskRepository;
    private readonly ReminderDiagnosticLogger _logger;
    private readonly SemaphoreSlim _scanLock = new(1, 1);

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private bool _started;
    private bool _disposed;

    public event EventHandler<ReminderEvent>? ReminderEventGenerated;

    public ReminderService(
        ReminderRepository reminderRepository,
        TaskRepository taskRepository,
        ReminderDiagnosticLogger logger)
    {
        _reminderRepository = reminderRepository ?? throw new ArgumentNullException(nameof(reminderRepository));
        _taskRepository = taskRepository ?? throw new ArgumentNullException(nameof(taskRepository));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_started)
        {
            return;
        }
        _started = true;

        _cts = new CancellationTokenSource();
        SystemEvents.PowerModeChanged += SystemEvents_PowerModeChanged;
        _logger.Log("Engine", $"Reminder engine started (IntervalSeconds={DefaultScanInterval.TotalSeconds:0}).");

        _loopTask = Task.Run(() => RunSchedulerLoopAsync(_cts.Token));
    }

    public async Task StopAsync()
    {
        if (!_started)
        {
            return;
        }
        _started = false;

        SystemEvents.PowerModeChanged -= SystemEvents_PowerModeChanged;

        if (_cts is not null)
        {
            try
            {
                await _cts.CancelAsync();
            }
            catch
            {
                // Ignore cancellation exceptions during shutdown.
            }
        }

        if (_loopTask is not null)
        {
            try
            {
                await _loopTask.WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch
            {
                // Ignore task cancellation or timeout on shutdown.
            }
            _loopTask = null;
        }

        _cts?.Dispose();
        _cts = null;

        _logger.Log("Engine", "Reminder engine stopped.");
    }

    public Task ScanNowAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return ScanForDueRemindersAsync(cancellationToken);
    }

    public async Task<DateTimeOffset> SnoozeTaskAsync(
        Guid taskId,
        TimeSpan duration,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!SupportedSnoozeDurations.Contains(duration))
        {
            throw new ArgumentOutOfRangeException(
                nameof(duration),
                duration,
                "Supported snooze durations are 10 minutes or 30 minutes.");
        }

        var now = DateTimeOffset.UtcNow;
        var snoozedUntilUtc = now.Add(duration);

        await _reminderRepository.SetSnoozeAsync(taskId, snoozedUntilUtc, now, cancellationToken);
        _logger.Log(
            "SnoozeCreated",
            $"Task={taskId:D} DurationMinutes={duration.TotalMinutes:0} SnoozedUntilUtc={snoozedUntilUtc.ToString("O", CultureInfo.InvariantCulture)}");

        return snoozedUntilUtc;
    }

    public Task<IReadOnlyList<ReminderEvent>> GetPendingEventsAsync(CancellationToken cancellationToken = default) =>
        _reminderRepository.GetPendingEventsAsync(cancellationToken);

    public Task<ReminderEvent?> GetEventByIdAsync(Guid eventId, CancellationToken cancellationToken = default) =>
        _reminderRepository.GetEventByIdAsync(eventId, cancellationToken);

    public Task<TaskItem?> GetTaskForEventAsync(Guid taskId, CancellationToken cancellationToken = default) =>
        _taskRepository.GetByIdAsync(taskId, cancellationToken);

    public async Task<bool> MarkEventDeliveredAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        var updated = await _reminderRepository.MarkEventDeliveredAsync(eventId, cancellationToken);
        if (updated)
        {
            _logger.Log("Delivered", $"Event={eventId:D}");
        }
        return updated;
    }

    public async Task<int> CancelPendingEventsForTaskAsync(Guid taskId, CancellationToken cancellationToken = default)
    {
        var cancelled = await _reminderRepository.CancelPendingEventsForTaskAsync(taskId, cancellationToken);
        if (cancelled > 0)
        {
            _logger.Log("Cancelled", $"Task={taskId:D} CancelledEvents={cancelled} Reason=ExplicitCancel");
        }
        return cancelled;
    }

    public async Task<bool> CancelEventByIdAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        var cancelled = await _reminderRepository.CancelEventByIdAsync(eventId, cancellationToken);
        if (cancelled)
        {
            _logger.Log("Cancelled", $"Event={eventId:D} Reason=StaleSchedule");
        }
        return cancelled;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        await StopAsync();
        _scanLock.Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        SystemEvents.PowerModeChanged -= SystemEvents_PowerModeChanged;

        if (_cts is not null)
        {
            try
            {
                _cts.Cancel();
            }
            catch
            {
                // Ignore cancellation exceptions during synchronous disposal.
            }
        }

        if (_loopTask is not null)
        {
            try
            {
                _loopTask.Wait(TimeSpan.FromSeconds(2));
            }
            catch
            {
                // Ignore task wait exceptions during synchronous disposal.
            }
            _loopTask = null;
        }

        _cts?.Dispose();
        _cts = null;
        _scanLock.Dispose();
        _started = false;

        _logger.Log("Engine", "Reminder engine disposed.");
    }

    private async Task RunSchedulerLoopAsync(CancellationToken cancellationToken)
    {
        await ScanForDueRemindersAsync(cancellationToken);

        using var timer = new PeriodicTimer(DefaultScanInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await ScanForDueRemindersAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown cancellation.
        }
    }

    private void SystemEvents_PowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume || _disposed || !_started || _cts is null)
        {
            return;
        }

        _logger.Log("Power", "Windows resumed from sleep; triggering immediate reminder scan.");
        var token = _cts.Token;
        _ = Task.Run(() => ScanForDueRemindersAsync(token), CancellationToken.None);
    }

    private async Task ScanForDueRemindersAsync(CancellationToken cancellationToken)
    {
        var lockAcquired = false;
        try
        {
            await _scanLock.WaitAsync(cancellationToken);
            lockAcquired = true;

            var tasks = await _reminderRepository.GetActiveReminderTasksAsync(cancellationToken);
            var now = DateTimeOffset.UtcNow;

            foreach (var task in tasks)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (task.IsCompleted)
                {
                    continue;
                }

                await ProcessTaskRemindersAsync(task, now, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown or cancellation.
        }
        catch (Exception ex)
        {
            _logger.Log("Error", $"Reminder scan failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            if (lockAcquired)
            {
                _scanLock.Release();
            }
        }
    }

    private async Task ProcessTaskRemindersAsync(
        TaskItem task,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        var scheduleVersion = Math.Max(1, task.ReminderScheduleVersion);

        if (task.SnoozedUntilUtc.HasValue)
        {
            var snoozedUntilUtc = task.SnoozedUntilUtc.Value.ToUniversalTime();
            if (nowUtc < snoozedUntilUtc)
            {
                return;
            }

            var snoozeEvent = new ReminderEvent
            {
                Id = Guid.NewGuid(),
                TaskId = task.Id,
                EventType = ReminderEventType.SnoozedReminder,
                ScheduledAtUtc = snoozedUntilUtc,
                CreatedAtUtc = nowUtc,
                Status = ReminderEventStatus.Pending,
                DeduplicationKey = $"{task.Id:D}:v{scheduleVersion}:SnoozedReminder:{snoozedUntilUtc.ToString("O", CultureInfo.InvariantCulture)}"
            };

            var inserted = await _reminderRepository.TryInsertSnoozedEventAndClearSnoozeAsync(
                snoozeEvent,
                scheduleVersion,
                snoozedUntilUtc,
                nowUtc,
                cancellationToken);

            if (inserted)
            {
                LogGeneratedEvent(snoozeEvent);
                ReminderEventGenerated?.Invoke(this, snoozeEvent);
            }

            return;
        }

        if (!task.DueAtUtc.HasValue || !task.ReminderMinutesBefore.HasValue)
        {
            return;
        }

        var dueAtUtc = task.DueAtUtc.Value.ToUniversalTime();
        var leadMinutes = task.ReminderMinutesBefore.Value;

        if (nowUtc >= dueAtUtc)
        {
            var deadlineEvent = new ReminderEvent
            {
                Id = Guid.NewGuid(),
                TaskId = task.Id,
                EventType = ReminderEventType.DeadlineReached,
                ScheduledAtUtc = dueAtUtc,
                CreatedAtUtc = nowUtc,
                Status = ReminderEventStatus.Pending,
                DeduplicationKey = $"{task.Id:D}:v{scheduleVersion}:DeadlineReached"
            };

            var inserted = await _reminderRepository.TryInsertReminderEventAsync(
                deadlineEvent,
                scheduleVersion,
                cancellationToken);

            if (inserted)
            {
                LogGeneratedEvent(deadlineEvent);
                ReminderEventGenerated?.Invoke(this, deadlineEvent);
            }

            return;
        }

        if (leadMinutes > 0)
        {
            var reminderAtUtc = dueAtUtc.AddMinutes(-leadMinutes);
            if (nowUtc >= reminderAtUtc)
            {
                var upcomingEvent = new ReminderEvent
                {
                    Id = Guid.NewGuid(),
                    TaskId = task.Id,
                    EventType = ReminderEventType.UpcomingDeadline,
                    ScheduledAtUtc = reminderAtUtc,
                    CreatedAtUtc = nowUtc,
                    Status = ReminderEventStatus.Pending,
                    DeduplicationKey = $"{task.Id:D}:v{scheduleVersion}:UpcomingDeadline"
                };

                var inserted = await _reminderRepository.TryInsertReminderEventAsync(
                    upcomingEvent,
                    scheduleVersion,
                    cancellationToken);

                if (inserted)
                {
                    LogGeneratedEvent(upcomingEvent);
                    ReminderEventGenerated?.Invoke(this, upcomingEvent);
                }
            }
        }
    }

    private void LogGeneratedEvent(ReminderEvent reminderEvent)
    {
        _logger.Log(
            "EventGenerated",
            $"Event={reminderEvent.Id:D} Type={reminderEvent.EventType} Task={reminderEvent.TaskId:D} ScheduledAtUtc={reminderEvent.ScheduledAtUtc.ToString("O", CultureInfo.InvariantCulture)} Status={reminderEvent.Status}");
    }
}
